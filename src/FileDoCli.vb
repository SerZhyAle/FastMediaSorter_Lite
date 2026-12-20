#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.ComponentModel
Imports System.Diagnostics
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

' Shared FileDO CLI execution and JSON verdict layer for x64 batch, scheduled and interactive
' file operations (FMSWIN-0976, FMSWIN-0977; APP-COMMANDS consumer of FileDO CLI cliVersion 1.1
' registered in FMSWIN-0974).
'
' Compiled into the x64 viewer (FastMediaSorter.Modern.vbproj), linked host-neutrally into
' Sza.ScheduledKit (Share Manager / scheduled engine) and Lite.Tests, and listed in
' FastMediaSorter.vbproj where the whole-file #If Not NETFRAMEWORK guard compiles it to nothing
' so the net48 x86 fallback keeps its in-process file operations untouched.
'
' Contract:
'   - Every operation runs filedo.exe with --json and nohist (never mutating the user's FileDO
'     command history) and reads both process exit code and JSON verdict/exitCode parity.
'   - When filedo.exe is missing, quarantined, blocked, or fails to start (or emits empty
'     output without mutating the target), callers receive False / Unavailable and fall back
'     to in-process .NET execution.
'   - Structured operational failures reported by a running filedo.exe (target-missing,
'     access-denied, protected-target, file-in-use, no-space, exists/conflict, bad-argument,
'     stopped) are mapped to matching .NET exceptions and HRESULTs so PathFailure.Classify,
'     FailureText.CauseOf, and ScheduledFailure.CodeOf keep exact behaviour without retrying
'     real file errors.

''' <summary>Outcome of <see cref="FileDoCli.TryUndoRun"/>.</summary>
Friend Enum FileDoUndoOutcome
    Unavailable = 0
    Restored = 1
    Conflict = 2
    Lost = 3
    Failed = 4
End Enum

''' <summary>Parsed answer from one invocation of filedo.exe --json.</summary>
Friend NotInheritable Class FileDoCliVerdict

    Friend Property Started As Boolean
    Friend Property UsableAnswer As Boolean
    Friend Property StartFailureReason As String = ""
    Friend Property ProcessExitCode As Integer = -1
    Friend Property JsonExitCode As Integer?
    Friend Property Command As String = ""
    Friend Property Status As String = ""
    Friend Property Verdict As String = ""
    Friend Property Reason As String = ""
    Friend Property Message As String = ""
    Friend Property HashHex As String = ""
    Friend Property UndoAvailable As Boolean
    Friend Property UndoStorage As String = ""
    Friend Property UndoRunId As Long
    Friend Property UndoRestoredCount As Long
    Friend Property UndoConflictCount As Long
    Friend Property UndoLostCount As Long
    Friend Property UndoFailedCount As Long
    Friend Property CopiedBytes As Long
    Friend Property MovedBytes As Long
    Friend Property DeletedFiles As Long
    Friend Property AlreadyThereFiles As Long
    Friend Property ReplacedFiles As Long
    Friend Property KeptFiles As Long
    Friend Property FailedFiles As Long
    Friend Property DifferentFiles As Long
    Friend Property OnlyInSource As Long
    Friend Property OnlyInTarget As Long
    Friend Property SameFiles As Long
    Friend Property RawOutput As String = ""

    Friend ReadOnly Property Succeeded As Boolean
        Get
            Return Started AndAlso
                   UsableAnswer AndAlso
                   ProcessExitCode = 0 AndAlso
                   String.Equals(Status, "done", StringComparison.OrdinalIgnoreCase)
        End Get
    End Property

    Friend Shared Function NotStarted(reason As String) As FileDoCliVerdict
        Return New FileDoCliVerdict With {
            .Started = False,
            .UsableAnswer = False,
            .StartFailureReason = If(reason, "")
        }
    End Function

End Class

''' <summary>Runs FileDO CLI operations with --json and provides structured verdict parsing and fallback decisions.</summary>
Friend Module FileDoCli

    Friend Const CliExeName As String = "filedo.exe"
    Friend Const OverrideEnvVar As String = "FMS_FILEDO_EXE"
    Friend Const DisableEnvVar As String = "FMS_FILEDO_DISABLE"
    Friend Const BundleFolderName As String = "filedo"

    Private Const HResultFileExists As Integer = &H80070050
    Private Const HResultSharingViolation As Integer = &H80070020
    Private Const HResultDiskFull As Integer = &H80070070
    Private Const RawLogLimit As Integer = 400

    ''' <summary>Injectable locator seam for unit tests; defaults to <see cref="FindExecutable"/>.</summary>
    Friend Property LocateExecutable As Func(Of String) = AddressOf FindExecutable

    ''' <summary>Injectable process execution seam for unit tests; defaults to <see cref="ExecuteProcess"/>.</summary>
    Friend Property RunProcess As Func(Of String, IReadOnlyList(Of String), CancellationToken, FileDoCliVerdict) = AddressOf ExecuteProcess

    ' ---------------------------------------------------------------------- locator ----

    Friend Function FindExecutable() As String
        If String.Equals(Environment.GetEnvironmentVariable(DisableEnvVar), "1", StringComparison.Ordinal) Then
            Return ""
        End If
        Return LocateFromDirectories(CandidateDirectories(), AddressOf File.Exists)
    End Function

    Friend Function LocateFromDirectories(candidateDirs As IEnumerable(Of String), exists As Func(Of String, Boolean)) As String
        If candidateDirs Is Nothing OrElse exists Is Nothing Then Return ""
        For Each dir As String In candidateDirs
            If String.IsNullOrWhiteSpace(dir) Then Continue For
            Dim folder As String = dir.Trim().Trim(""""c)
            If Not Path.IsPathFullyQualified(folder) Then Continue For
            Dim candidate As String
            Try
                candidate = Path.Combine(folder, CliExeName)
            Catch ex As ArgumentException
                Continue For
            End Try
            If exists(candidate) Then Return candidate
        Next
        Return ""
    End Function

    Private Iterator Function CandidateDirectories() As IEnumerable(Of String)
        Dim appDir As String = ResolveApplicationDirectory()
        If appDir.Length > 0 Then Yield Path.Combine(appDir, BundleFolderName)

        Dim overridePath As String = If(Environment.GetEnvironmentVariable(OverrideEnvVar), "").Trim().Trim(""""c)
        If overridePath.Length > 0 AndAlso
           Path.IsPathFullyQualified(overridePath) AndAlso
           String.Equals(Path.GetFileName(overridePath), CliExeName, StringComparison.OrdinalIgnoreCase) Then
            Dim overrideDir As String = Path.GetDirectoryName(overridePath)
            If Not String.IsNullOrEmpty(overrideDir) Then Yield overrideDir
        End If

#If DEBUG Then
        Dim cursor As String = appDir
        For level As Integer = 0 To 6
            If String.IsNullOrEmpty(cursor) Then Exit For
            Yield Path.Combine(cursor, "payload", BundleFolderName)
            cursor = Path.GetDirectoryName(cursor)
        Next
#End If

        For Each dir As String In If(Environment.GetEnvironmentVariable("PATH"), "").Split(";"c)
            If dir.Trim().Length > 0 Then Yield dir
        Next
    End Function

    Private Function ResolveApplicationDirectory() As String
        Try
            Dim procPath As String = Environment.ProcessPath
            If Not String.IsNullOrEmpty(procPath) Then
                Dim procDir As String = Path.GetDirectoryName(procPath)
                If Not String.IsNullOrEmpty(procDir) Then Return procDir
            End If
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is IOException
        End Try
        Try
            Dim baseDir As String = AppContext.BaseDirectory
            If Not String.IsNullOrEmpty(baseDir) Then
                Return baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            End If
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is IOException
        End Try
        Return ""
    End Function

    Private Function ResolveExecutable(explicitExe As String) As String
        If explicitExe IsNot Nothing Then Return explicitExe.Trim()
        If LocateExecutable Is Nothing Then Return ""
        Return If(LocateExecutable.Invoke(), "").Trim()
    End Function

    ' ------------------------------------------------------------- argument builders ----

    Friend Function BuildCopyArguments(sourcePath As String, destPath As String, overwrite As Boolean, permanentReplace As Boolean) As IReadOnlyList(Of String)
        Dim args As New List(Of String)(7) From {"copy", sourcePath, destPath}
        If overwrite Then args.Add("--replace")
        If permanentReplace Then args.Add("--permanent")
        args.Add("--json")
        args.Add("nohist")
        Return args
    End Function

    Friend Function BuildMoveArguments(sourcePath As String, destPath As String, overwrite As Boolean, permanentReplace As Boolean) As IReadOnlyList(Of String)
        Dim args As New List(Of String)(8) From {"move", sourcePath, destPath}
        If overwrite Then args.Add("--replace")
        args.Add("--yes")
        If permanentReplace Then args.Add("--permanent")
        args.Add("--json")
        args.Add("nohist")
        Return args
    End Function

    Friend Function BuildDeleteArguments(targetPath As String, permanent As Boolean) As IReadOnlyList(Of String)
        Dim args As New List(Of String)(6) From {"delete", targetPath, "--yes"}
        If permanent Then args.Add("--permanent")
        args.Add("--json")
        args.Add("nohist")
        Return args
    End Function

    Friend Function BuildHashArguments(targetPath As String, Optional algorithm As String = "sha256") As IReadOnlyList(Of String)
        Dim algo As String = If(String.IsNullOrWhiteSpace(algorithm), "sha256", algorithm.Trim().ToLowerInvariant())
        Return New List(Of String)(6) From {"hash", targetPath, "--algo", algo, "--json", "nohist"}
    End Function

    Friend Function BuildCompareArguments(sourceDir As String, destDir As String, Optional byHash As Boolean = True) As IReadOnlyList(Of String)
        Dim args As New List(Of String)(7) From {"compare", sourceDir, destDir, "--strict"}
        If byHash Then args.Add("--by-hash")
        args.Add("--json")
        args.Add("nohist")
        Return args
    End Function

    Friend Function BuildUndoArguments(runId As Long) As IReadOnlyList(Of String)
        Return New List(Of String)(4) From {"undo", runId.ToString(Globalization.CultureInfo.InvariantCulture), "--json", "nohist"}
    End Function

    ' ------------------------------------------------------------------ JSON parsing ----

    Friend Function ParseResponse(processExitCode As Integer, stdout As String) As FileDoCliVerdict
        Dim result As New FileDoCliVerdict With {
            .Started = True,
            .ProcessExitCode = processExitCode,
            .RawOutput = TrimForLog(stdout)
        }
        Dim jsonText As String = ExtractJsonObject(stdout)
        If jsonText.Length = 0 Then Return result

        Try
            Using doc As JsonDocument = JsonDocument.Parse(jsonText)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return result

                result.Command = ReadString(root, "command")
                result.Status = ReadString(root, "status")
                result.Verdict = ReadString(root, "verdict")
                result.Reason = ReadString(root, "reason")
                result.Message = ReadString(root, "message")
                result.JsonExitCode = ReadNullableInt(root, "exitCode")

                Dim numbers As JsonElement
                If root.TryGetProperty("numbers", numbers) AndAlso numbers.ValueKind = JsonValueKind.Object Then
                    result.CopiedBytes = ReadLong(numbers, "copiedBytes")
                    result.MovedBytes = ReadLong(numbers, "movedBytes")
                    result.DeletedFiles = ReadLong(numbers, "deletedFiles")
                    result.AlreadyThereFiles = ReadLong(numbers, "alreadyThereFiles")
                    result.ReplacedFiles = ReadLong(numbers, "replacedFiles")
                    result.KeptFiles = ReadLong(numbers, "keptFiles")
                    result.FailedFiles = ReadLong(numbers, "failedFiles")
                    result.DifferentFiles = ReadLong(numbers, "differentFiles")
                    result.OnlyInSource = ReadLong(numbers, "onlyInSource")
                    result.OnlyInTarget = ReadLong(numbers, "onlyInTarget")
                    result.SameFiles = ReadLong(numbers, "sameFiles")
                    result.UndoRunId = ReadLong(numbers, "runId")
                    result.UndoRestoredCount = ReadLong(numbers, "restoredCount")
                    result.UndoConflictCount = ReadLong(numbers, "conflictCount")
                    result.UndoLostCount = ReadLong(numbers, "lostCount")
                    result.UndoFailedCount = ReadLong(numbers, "failedCount")
                End If

                Dim undoEl As JsonElement
                If root.TryGetProperty("undo", undoEl) AndAlso undoEl.ValueKind = JsonValueKind.Object Then
                    result.UndoAvailable = ReadBool(undoEl, "available")
                    result.UndoStorage = ReadString(undoEl, "storage")
                    Dim runId As Long = ReadLong(undoEl, "runId")
                    If runId > 0 Then result.UndoRunId = runId
                End If

                Dim dataEl As JsonElement
                If root.TryGetProperty("data", dataEl) AndAlso dataEl.ValueKind = JsonValueKind.Object Then
                    Dim hashText As String = ReadString(dataEl, "hash")
                    If hashText.Length > 0 Then result.HashHex = hashText
                    If result.UndoStorage.Length = 0 Then
                        result.UndoStorage = ReadString(dataEl, "storage")
                    End If
                    If result.UndoRunId <= 0 Then
                        Dim dataRunId As Long = ReadLong(dataEl, "runId")
                        If dataRunId > 0 Then result.UndoRunId = dataRunId
                    End If
                End If

                result.UsableAnswer = result.JsonExitCode.HasValue AndAlso
                                      result.JsonExitCode.Value = processExitCode AndAlso
                                      result.Status.Length > 0 AndAlso
                                      result.Verdict.Length > 0
            End Using
        Catch ex As JsonException
            result.UsableAnswer = False
        End Try
        Return result
    End Function

    Private Function ExtractJsonObject(stdout As String) As String
        If String.IsNullOrWhiteSpace(stdout) Then Return ""
        Dim trimmed As String = stdout.Trim()
        If trimmed.StartsWith("{", StringComparison.Ordinal) AndAlso trimmed.EndsWith("}", StringComparison.Ordinal) Then
            Return trimmed
        End If
        Dim lines As String() = trimmed.Split(New Char() {Convert.ToChar(13), Convert.ToChar(10)}, StringSplitOptions.RemoveEmptyEntries)
        For i As Integer = lines.Length - 1 To 0 Step -1
            Dim candidate As String = lines(i).Trim()
            If candidate.StartsWith("{", StringComparison.Ordinal) AndAlso candidate.EndsWith("}", StringComparison.Ordinal) Then
                Return candidate
            End If
        Next
        Return ""
    End Function

    Private Function ReadString(parent As JsonElement, propertyName As String) As String
        Dim value As JsonElement
        If parent.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.String Then
            Return If(value.GetString(), "")
        End If
        Return ""
    End Function

    Private Function ReadNullableInt(parent As JsonElement, propertyName As String) As Integer?
        Dim value As JsonElement
        If parent.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.Number Then
            Dim parsed As Integer
            If value.TryGetInt32(parsed) Then Return parsed
        End If
        Return Nothing
    End Function

    Private Function ReadLong(parent As JsonElement, propertyName As String) As Long
        Dim value As JsonElement
        If parent.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.Number Then
            Dim parsed As Long
            If value.TryGetInt64(parsed) Then Return parsed
        End If
        Return 0L
    End Function

    Private Function ReadBool(parent As JsonElement, propertyName As String) As Boolean
        Dim value As JsonElement
        If parent.TryGetProperty(propertyName, value) Then
            If value.ValueKind = JsonValueKind.True Then Return True
            If value.ValueKind = JsonValueKind.False Then Return False
        End If
        Return False
    End Function

    Private Function TrimForLog(text As String) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Dim trimmed As String = text.Trim()
        If trimmed.Length <= RawLogLimit Then Return trimmed
        Return trimmed.Substring(0, RawLogLimit)
    End Function

    ' ------------------------------------------------------------- exception mapping ----

    ''' <summary>Maps a non-success FileDO verdict to the .NET exception and HRESULT expected by PathFailure / ScheduledFailure.</summary>
    Friend Function ToException(verdict As FileDoCliVerdict, Optional targetPath As String = "") As Exception
        If verdict Is Nothing Then Return New IOException("FileDO returned no verdict.")
        Dim reason As String = If(verdict.Reason, "").Trim().ToLowerInvariant()
        Dim msg As String = If(String.IsNullOrWhiteSpace(verdict.Message),
                               "FileDO " & If(verdict.Command, "operation") & " failed (exit " & verdict.ProcessExitCode.ToString(Globalization.CultureInfo.InvariantCulture) & ").",
                               verdict.Message)

        If verdict.ProcessExitCode = 16 OrElse String.Equals(verdict.Status, "stopped", StringComparison.OrdinalIgnoreCase) Then
            Return New OperationCanceledException(msg)
        End If
        If reason = "file-in-use" OrElse reason = "locked" OrElse reason = "sharing-violation" Then
            Return New IOException(msg, HResultSharingViolation)
        End If
        If reason = "exists" OrElse reason = "destination-exists" OrElse reason = "conflict" OrElse
           verdict.UndoConflictCount > 0L OrElse
           (reason = "incomplete" AndAlso verdict.KeptFiles > 0) OrElse
           (verdict.ProcessExitCode = 10 AndAlso msg.IndexOf("already exists", StringComparison.OrdinalIgnoreCase) >= 0) Then
            Return New IOException(msg, HResultFileExists)
        End If
        If reason = "no-space" OrElse reason = "disk-full" OrElse verdict.ProcessExitCode = 13 Then
            Return New IOException(msg, HResultDiskFull)
        End If
        If reason = "access-denied" OrElse reason = "permission-denied" OrElse reason = "protected-target" OrElse verdict.ProcessExitCode = 12 Then
            Return New UnauthorizedAccessException(msg)
        End If
        If reason = "target-missing" OrElse reason = "not-found" OrElse verdict.UndoLostCount > 0L OrElse verdict.ProcessExitCode = 11 Then
            Return New FileNotFoundException(msg, If(targetPath, ""))
        End If
        If reason = "bad-argument" OrElse reason = "invalid-path" OrElse verdict.ProcessExitCode = 10 Then
            Return New ArgumentException(msg)
        End If
        Return New IOException(msg)
    End Function

    ' ---------------------------------------------------------------- process runner ----

    Friend Function ExecuteProcess(exePath As String, args As IReadOnlyList(Of String), Optional ct As CancellationToken = Nothing) As FileDoCliVerdict
        ct.ThrowIfCancellationRequested()
        If String.IsNullOrWhiteSpace(exePath) OrElse Not File.Exists(exePath) Then
            Return FileDoCliVerdict.NotStarted("missing")
        End If

        Dim info As New ProcessStartInfo(exePath) With {
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardInput = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .StandardOutputEncoding = New UTF8Encoding(False),
            .StandardErrorEncoding = New UTF8Encoding(False),
            .WorkingDirectory = If(Path.GetDirectoryName(exePath), "")
        }
        If args IsNot Nothing Then
            For Each arg As String In args
                info.ArgumentList.Add(If(arg, ""))
            Next
        End If
        info.Environment("FILEDO_AUTO_CONFIRM") = "1"
        info.Environment("FILEDO_NO_UI") = "1"

        Dim child As Process
        Try
            child = Process.Start(info)
        Catch ex As Exception When TypeOf ex Is Win32Exception OrElse
                                   TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is FileNotFoundException OrElse
                                   TypeOf ex Is InvalidOperationException OrElse
                                   TypeOf ex Is IOException
            AppFileLogger.LogException("FileDoCli: failed to start filedo.exe; using in-process fallback", ex)
            Return FileDoCliVerdict.NotStarted(ex.GetType().Name)
        End Try
        If child Is Nothing Then
            Return FileDoCliVerdict.NotStarted("null-process")
        End If

        Using child
            Try
                child.StandardInput.Close()
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is InvalidOperationException
            End Try

            Dim stdoutTask As Task(Of String) = child.StandardOutput.ReadToEndAsync()
            Dim stderrTask As Task(Of String) = child.StandardError.ReadToEndAsync()

            Using registration As CancellationTokenRegistration = ct.Register(
                Sub()
                    Try
                        If Not child.HasExited Then child.Kill(entireProcessTree:=True)
                    Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is Win32Exception
                    End Try
                End Sub)
                child.WaitForExit()
            End Using

            ct.ThrowIfCancellationRequested()
            Dim stdout As String = stdoutTask.GetAwaiter().GetResult()
            Dim stderrText As String = stderrTask.GetAwaiter().GetResult()
            Dim verdict As FileDoCliVerdict = ParseResponse(child.ExitCode, stdout)
            If Not verdict.UsableAnswer AndAlso verdict.RawOutput.Length = 0 AndAlso Not String.IsNullOrWhiteSpace(stderrText) Then
                verdict.RawOutput = TrimForLog(stderrText)
            End If
            Return verdict
        End Using
    End Function

    ' ------------------------------------------------------------- operation helpers ----

    ''' <summary>
    ''' Copies one file through filedo.exe --json. Returns True when FileDO completed the copy;
    ''' returns False when FileDO is missing, quarantined, or could not start (caller runs in-process fallback).
    ''' Throws a mapped exception when FileDO ran and reported an operational failure.
    ''' </summary>
    Friend Function TryCopyFile(sourcePath As String, destPath As String, overwrite As Boolean, permanentReplace As Boolean,
                                ct As CancellationToken, ByRef verdict As FileDoCliVerdict, Optional exePath As String = Nothing) As Boolean
        ct.ThrowIfCancellationRequested()
        Dim exe As String = ResolveExecutable(exePath)
        If exe.Length = 0 Then
            verdict = FileDoCliVerdict.NotStarted("missing")
            Return False
        End If
        Dim args As IReadOnlyList(Of String) = BuildCopyArguments(sourcePath, destPath, overwrite, permanentReplace)
        verdict = RunProcess(exe, args, ct)
        If Not verdict.Started Then Return False
        If verdict.Succeeded Then Return True
        If Not verdict.UsableAnswer Then
            AppFileLogger.WriteLine("FileDoCli copy friction (exit " & verdict.ProcessExitCode.ToString(Globalization.CultureInfo.InvariantCulture) & "): " & verdict.RawOutput)
            If verdict.RawOutput.Length = 0 AndAlso Not File.Exists(destPath) Then Return False
        End If
        Throw ToException(verdict, sourcePath)
    End Function

    ''' <summary>
    ''' Moves one file through filedo.exe --json. Returns True when FileDO completed the move;
    ''' returns False when FileDO is missing, quarantined, or could not start (caller runs in-process fallback).
    ''' Throws a mapped exception when FileDO ran and reported an operational failure.
    ''' </summary>
    Friend Function TryMoveFile(sourcePath As String, destPath As String, overwrite As Boolean, permanentReplace As Boolean,
                                ct As CancellationToken, ByRef verdict As FileDoCliVerdict, Optional exePath As String = Nothing) As Boolean
        ct.ThrowIfCancellationRequested()
        Dim exe As String = ResolveExecutable(exePath)
        If exe.Length = 0 Then
            verdict = FileDoCliVerdict.NotStarted("missing")
            Return False
        End If
        Dim args As IReadOnlyList(Of String) = BuildMoveArguments(sourcePath, destPath, overwrite, permanentReplace)
        verdict = RunProcess(exe, args, ct)
        If Not verdict.Started Then Return False
        If verdict.Succeeded Then Return True
        If Not verdict.UsableAnswer Then
            AppFileLogger.WriteLine("FileDoCli move friction (exit " & verdict.ProcessExitCode.ToString(Globalization.CultureInfo.InvariantCulture) & "): " & verdict.RawOutput)
            If verdict.RawOutput.Length = 0 AndAlso File.Exists(sourcePath) Then Return False
        End If
        Throw ToException(verdict, sourcePath)
    End Function

    ''' <summary>
    ''' Deletes one file through filedo.exe --json (Recycle Bin when permanent=False, permanent when permanent=True).
    ''' Returns True when FileDO completed the delete; returns False when FileDO is missing, quarantined, or could not start.
    ''' Throws a mapped exception when FileDO ran and reported an operational failure.
    ''' </summary>
    Friend Function TryDeleteFile(targetPath As String, permanent As Boolean, ct As CancellationToken,
                                  ByRef verdict As FileDoCliVerdict, Optional exePath As String = Nothing) As Boolean
        ct.ThrowIfCancellationRequested()
        Dim exe As String = ResolveExecutable(exePath)
        If exe.Length = 0 Then
            verdict = FileDoCliVerdict.NotStarted("missing")
            Return False
        End If
        Dim args As IReadOnlyList(Of String) = BuildDeleteArguments(targetPath, permanent)
        verdict = RunProcess(exe, args, ct)
        If Not verdict.Started Then Return False
        If verdict.Succeeded Then Return True
        If Not verdict.UsableAnswer Then
            AppFileLogger.WriteLine("FileDoCli delete friction (exit " & verdict.ProcessExitCode.ToString(Globalization.CultureInfo.InvariantCulture) & "): " & verdict.RawOutput)
            If verdict.RawOutput.Length = 0 AndAlso File.Exists(targetPath) Then Return False
        End If
        Throw ToException(verdict, targetPath)
    End Function

    ''' <summary>
    ''' Reverses a numbered FileDO run (<c>filedo undo &lt;run-id&gt; --json nohist</c>).
    ''' Returns <see cref="FileDoUndoOutcome.Unavailable"/> when <paramref name="runId"/> is not positive
    ''' or filedo.exe is missing, quarantined, or could not start (caller falls back in-process).
    ''' </summary>
    Friend Function TryUndoRun(runId As Long, ct As CancellationToken, ByRef verdict As FileDoCliVerdict,
                               Optional exePath As String = Nothing) As FileDoUndoOutcome
        ct.ThrowIfCancellationRequested()
        If runId <= 0L Then
            verdict = FileDoCliVerdict.NotStarted("invalid-run-id")
            Return FileDoUndoOutcome.Unavailable
        End If
        Dim exe As String = ResolveExecutable(exePath)
        If exe.Length = 0 Then
            verdict = FileDoCliVerdict.NotStarted("missing")
            Return FileDoUndoOutcome.Unavailable
        End If
        Dim args As IReadOnlyList(Of String) = BuildUndoArguments(runId)
        verdict = RunProcess(exe, args, ct)
        If Not verdict.Started Then Return FileDoUndoOutcome.Unavailable
        If verdict.Succeeded Then
            If verdict.UndoConflictCount > 0L Then Return FileDoUndoOutcome.Conflict
            If verdict.UndoLostCount > 0L AndAlso verdict.UndoRestoredCount = 0L Then Return FileDoUndoOutcome.Lost
            Return FileDoUndoOutcome.Restored
        End If
        If Not verdict.UsableAnswer Then
            AppFileLogger.WriteLine("FileDoCli undo friction (exit " & verdict.ProcessExitCode.ToString(Globalization.CultureInfo.InvariantCulture) & "): " & verdict.RawOutput)
            If verdict.RawOutput.Length = 0 Then Return FileDoUndoOutcome.Unavailable
            Return FileDoUndoOutcome.Failed
        End If
        If verdict.UndoConflictCount > 0L Then Return FileDoUndoOutcome.Conflict
        If verdict.UndoLostCount > 0L AndAlso verdict.UndoFailedCount = 0L Then Return FileDoUndoOutcome.Lost
        Dim reason As String = If(verdict.Reason, "").Trim().ToLowerInvariant()
        If reason = "target-missing" OrElse reason = "not-found" OrElse verdict.ProcessExitCode = 11 Then
            Return FileDoUndoOutcome.Lost
        End If
        Return FileDoUndoOutcome.Failed
    End Function

    ''' <summary>
    ''' Computes the SHA-256 digest of a local file via filedo.exe hash --algo sha256 --json.
    ''' Returns True with a 32-byte digest on success; returns False when FileDO is unavailable
    ''' or returned an unusable answer so the caller computes the hash in-process.
    ''' </summary>
    Friend Function TryHashFileSha256(filePath As String, ct As CancellationToken, ByRef hashBytes As Byte(),
                                      Optional exePath As String = Nothing) As Boolean
        hashBytes = Nothing
        ct.ThrowIfCancellationRequested()
        Dim exe As String = ResolveExecutable(exePath)
        If exe.Length = 0 Then Return False
        Dim args As IReadOnlyList(Of String) = BuildHashArguments(filePath, "sha256")
        Dim verdict As FileDoCliVerdict = RunProcess(exe, args, ct)
        If Not verdict.Started Then Return False
        If Not verdict.Succeeded Then
            If Not verdict.UsableAnswer Then
                AppFileLogger.WriteLine("FileDoCli hash friction (exit " & verdict.ProcessExitCode.ToString(Globalization.CultureInfo.InvariantCulture) & "): " & verdict.RawOutput)
            End If
            Return False
        End If
        If verdict.HashHex.Length <> 64 Then Return False
        Try
            Dim bytes As Byte() = Convert.FromHexString(verdict.HashHex)
            If bytes.Length <> 32 Then Return False
            hashBytes = bytes
            Return True
        Catch ex As FormatException
            Return False
        End Try
    End Function

    ''' <summary>Computes SHA-256 of a local file via FileDO with in-process fallback.</summary>
    Friend Function ComputeFileSha256(filePath As String, Optional ct As CancellationToken = Nothing,
                                      Optional exePath As String = Nothing) As Byte()
        Dim digest As Byte() = Nothing
        If TryHashFileSha256(filePath, ct, digest, exePath) Then Return digest
        ct.ThrowIfCancellationRequested()
        Using stream As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, 81920)
            Using sha As SHA256 = SHA256.Create()
                Return sha.ComputeHash(stream)
            End Using
        End Using
    End Function

    ''' <summary>
    ''' Compares two directory trees via filedo.exe compare --strict [--by-hash] --json.
    ''' Returns True when FileDO gave a definite verdict (setting <paramref name="equal"/>);
    ''' returns False when FileDO is unavailable or returned an unusable answer so the caller can fall back in-process.
    ''' </summary>
    Friend Function TryCompareDirectories(sourceDir As String, destDir As String, byHash As Boolean, ct As CancellationToken,
                                          ByRef equal As Boolean, ByRef verdict As FileDoCliVerdict, Optional exePath As String = Nothing) As Boolean
        equal = False
        ct.ThrowIfCancellationRequested()
        Dim exe As String = ResolveExecutable(exePath)
        If exe.Length = 0 Then
            verdict = FileDoCliVerdict.NotStarted("missing")
            Return False
        End If
        Dim args As IReadOnlyList(Of String) = BuildCompareArguments(sourceDir, destDir, byHash)
        verdict = RunProcess(exe, args, ct)
        If Not verdict.Started OrElse Not verdict.UsableAnswer Then
            If verdict.Started AndAlso Not verdict.UsableAnswer Then
                AppFileLogger.WriteLine("FileDoCli compare friction (exit " & verdict.ProcessExitCode.ToString(Globalization.CultureInfo.InvariantCulture) & "): " & verdict.RawOutput)
            End If
            Return False
        End If
        If verdict.ProcessExitCode = 0 AndAlso String.Equals(verdict.Status, "done", StringComparison.OrdinalIgnoreCase) Then
            equal = True
            Return True
        End If
        If verdict.ProcessExitCode = 1 AndAlso
           (String.Equals(verdict.Reason, "compare-differs", StringComparison.OrdinalIgnoreCase) OrElse
            verdict.DifferentFiles > 0 OrElse verdict.OnlyInSource > 0 OrElse verdict.OnlyInTarget > 0) Then
            equal = False
            Return True
        End If
        If verdict.ProcessExitCode = 11 OrElse verdict.ProcessExitCode = 12 OrElse verdict.ProcessExitCode = 16 Then
            Throw ToException(verdict, sourceDir)
        End If
        Return False
    End Function

    ''' <summary>Compares two directory trees via FileDO with in-process fallback when FileDO is unavailable.</summary>
    Friend Function CompareDirectories(sourceDir As String, destDir As String, Optional byHash As Boolean = True,
                                       Optional ct As CancellationToken = Nothing, Optional exePath As String = Nothing) As Boolean
        Dim equal As Boolean = False
        Dim verdict As FileDoCliVerdict = Nothing
        If TryCompareDirectories(sourceDir, destDir, byHash, ct, equal, verdict, exePath) Then
            Return equal
        End If
        Return CompareDirectoriesInProcess(sourceDir, destDir, byHash, ct)
    End Function

    ''' <summary>In-process directory comparison fallback (relative paths, lengths, and optional SHA-256 content equality).</summary>
    Friend Function CompareDirectoriesInProcess(sourceDir As String, destDir As String, byHash As Boolean, ct As CancellationToken) As Boolean
        ct.ThrowIfCancellationRequested()
        If Not Directory.Exists(sourceDir) Then Throw New DirectoryNotFoundException("Directory not found: " & sourceDir)
        If Not Directory.Exists(destDir) Then Throw New DirectoryNotFoundException("Directory not found: " & destDir)

        Dim leftFiles As Dictionary(Of String, FileInfo) = CollectTreeFiles(sourceDir, ct)
        Dim rightFiles As Dictionary(Of String, FileInfo) = CollectTreeFiles(destDir, ct)
        If leftFiles.Count <> rightFiles.Count Then Return False

        For Each pair As KeyValuePair(Of String, FileInfo) In leftFiles
            ct.ThrowIfCancellationRequested()
            Dim other As FileInfo = Nothing
            If Not rightFiles.TryGetValue(pair.Key, other) Then Return False
            If pair.Value.Length <> other.Length Then Return False
            If byHash Then
                Dim leftHash As Byte() = ComputeSha256InProcess(pair.Value.FullName)
                Dim rightHash As Byte() = ComputeSha256InProcess(other.FullName)
                If Not CryptographicOperations.FixedTimeEquals(leftHash, rightHash) Then Return False
            Else
                If pair.Value.LastWriteTimeUtc <> other.LastWriteTimeUtc Then Return False
            End If
        Next
        Return True
    End Function

    Private Function CollectTreeFiles(rootDir As String, ct As CancellationToken) As Dictionary(Of String, FileInfo)
        Dim fullRoot As String = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        Dim result As New Dictionary(Of String, FileInfo)(StringComparer.OrdinalIgnoreCase)
        Dim stack As New Stack(Of DirectoryInfo)()
        stack.Push(New DirectoryInfo(fullRoot))
        While stack.Count > 0
            ct.ThrowIfCancellationRequested()
            Dim current As DirectoryInfo = stack.Pop()
            For Each entry As FileSystemInfo In current.EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly)
                ct.ThrowIfCancellationRequested()
                If (entry.Attributes And FileAttributes.ReparsePoint) <> 0 Then Continue For
                Dim subDir As DirectoryInfo = TryCast(entry, DirectoryInfo)
                If subDir IsNot Nothing Then
                    stack.Push(subDir)
                Else
                    Dim fileEntry As FileInfo = TryCast(entry, FileInfo)
                    If fileEntry IsNot Nothing Then
                        Dim relative As String = Path.GetRelativePath(fullRoot, fileEntry.FullName)
                        result(relative) = fileEntry
                    End If
                End If
            Next
        End While
        Return result
    End Function

    Private Function ComputeSha256InProcess(filePath As String) As Byte()
        Using stream As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, 81920)
            Using sha As SHA256 = SHA256.Create()
                Return sha.ComputeHash(stream)
            End Using
        End Using
    End Function

End Module
#End If
