Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.Text

''' <summary>
''' High-level structured outcome category for a FileDO CLI invocation
''' (WINDOWS-FILE-ENGINE v0.1 rules 14-16 and 18).
''' </summary>
Public Enum FileEngineOutcomeKind
    Succeeded = 0
    FallbackRequired = 1
    Stopped = 2
    PartialFailure = 3
    FileInUse = 4
    ContainerBusy = 5
    TargetMissing = 6
    AccessDenied = 7
    VolumeFull = 8
    AlreadyExists = 9
    ContainerError = 10
    BadArgument = 11
    IoOrNetworkError = 12
    OperationalFailure = 13
End Enum

''' <summary>
''' One item reported in clashList or failedList of a multi-item operation.
''' </summary>
Public NotInheritable Class FileEngineItemIssue
    Public Property Kind As String = ""
    Public Property Path As String = ""
    Public Property TargetPath As String = ""
    Public Property Reason As String = ""
End Class

''' <summary>
''' Structured counts parsed from a FileDO JSON response.
''' </summary>
Public NotInheritable Class FileEngineCounts
    Public Property CopiedFiles As Long
    Public Property CopiedBytes As Long
    Public Property MovedFiles As Long
    Public Property MovedBytes As Long
    Public Property DeletedFiles As Long
    Public Property AlreadyThereFiles As Long
    Public Property ReplacedFiles As Long
    Public Property KeptFiles As Long
    Public Property FailedFiles As Long
    Public Property SkippedFiles As Long
    Public Property DifferentFiles As Long
    Public Property OnlyInSource As Long
    Public Property OnlyInTarget As Long
    Public Property SameFiles As Long
    Public Property ClashCount As Long
    Public Property FailedListCount As Long
    Public Property AllNumbers As IReadOnlyDictionary(Of String, Long) = New ReadOnlyDictionary(Of String, Long)(New Dictionary(Of String, Long)(StringComparer.Ordinal))
End Class

''' <summary>
''' Outcome of calling undo &lt;runId&gt; --json against the host-isolated FILEDO_STATE_DIR.
''' </summary>
Public Enum FileEngineUndoOutcomeKind
    FallbackRequired = 0
    Restored = 1
    Conflict = 2
    Lost = 3
    Failed = 4
End Enum

''' <summary>
''' Structured result of an isolated undo invocation (WINDOWS-FILE-ENGINE v0.1 rule 15).
''' </summary>
Public NotInheritable Class FileEngineUndoResult
    Public Property RunId As Long
    Public Property Outcome As FileEngineUndoOutcomeKind = FileEngineUndoOutcomeKind.FallbackRequired
    Public Property Restored As Long
    Public Property Conflict As Long
    Public Property Lost As Long
    Public Property Failed As Long
    Public Property FallbackKind As FileEngineFallbackKind = FileEngineFallbackKind.None
    Public Property ShouldFallback As Boolean
    Public Property DiagnosticToken As String = ""
    Public Property RawResult As FileEngineExecutionResult
End Class

''' <summary>
''' One holding process returned by non-elevated filedo holders --json.
''' </summary>
Public NotInheritable Class FileEngineHolderEntry
    Public Property ProcessId As Integer
    Public Property ProcessName As String = ""
    Public Property ExecutablePath As String = ""
    Public Property FilePath As String = ""
End Class

''' <summary>
''' Structured result of non-elevated filedo holders lookup (WINDOWS-FILE-ENGINE v0.1 rule 14).
''' </summary>
Public NotInheritable Class FileEngineHoldersResult
    Public Property Succeeded As Boolean
    Public Property FallbackKind As FileEngineFallbackKind = FileEngineFallbackKind.None
    Public Property ShouldFallback As Boolean
    Public Property CheckedFiles As Long
    Public Property HolderCount As Long
    Public Property Incomplete As Boolean
    Public Property Truncated As Boolean
    Public Property Holders As IReadOnlyList(Of FileEngineHolderEntry) = Array.Empty(Of FileEngineHolderEntry)()
    Public Property DiagnosticToken As String = ""
End Class

''' <summary>
''' Structured execution outcome. Raw FileDO English message text is intentionally kept internal
''' so host products never display it as user copy or leak raw paths/secrets into logs
''' (WINDOWS-FILE-ENGINE v0.1 rules 16 and 18).
''' </summary>
Public NotInheritable Class FileEngineExecutionResult

    Public Property Started As Boolean
    Public Property UsableAnswer As Boolean
    Public Property Succeeded As Boolean
    Public Property ShouldFallback As Boolean
    Public Property FallbackKind As FileEngineFallbackKind = FileEngineFallbackKind.None
    Public Property OutcomeKind As FileEngineOutcomeKind = FileEngineOutcomeKind.OperationalFailure
    Public Property ProcessExitCode As Integer = -1
    Public Property JsonExitCode As Integer?
    Public Property Command As String = ""
    Public Property Status As String = ""
    Public Property Verdict As FileEngineVerdict = FileEngineVerdict.NotProven
    Public Property VerdictRaw As String = ""
    Public Property Reason As String = ""
    Public Property UndoAvailable As Boolean
    Public Property UndoRunId As Long
    Public Property UndoStorage As String = ""
    Public Property Counts As FileEngineCounts = New FileEngineCounts()
    Public Property ClashList As IReadOnlyList(Of FileEngineItemIssue) = Array.Empty(Of FileEngineItemIssue)()
    Public Property FailedList As IReadOnlyList(Of FileEngineItemIssue) = Array.Empty(Of FileEngineItemIssue)()
    Public Property Data As IReadOnlyDictionary(Of String, Object) = New ReadOnlyDictionary(Of String, Object)(New Dictionary(Of String, Object)(StringComparer.Ordinal))
    Public Property Events As IReadOnlyList(Of FileEngineEvent) = Array.Empty(Of FileEngineEvent)()
    Public Property StopRequested As Boolean
    Public Property TerminatedByJobObject As Boolean
    Public Property DiagnosticToken As String = ""

    ''' <summary>Kept Friend only; never exposed publicly as user-facing copy or logged.</summary>
    Friend Property RawMessage As String = ""

    Public ReadOnly Property IsBusyFile As Boolean
        Get
            Return OutcomeKind = FileEngineOutcomeKind.FileInUse OrElse
                   OutcomeKind = FileEngineOutcomeKind.ContainerBusy
        End Get
    End Property

    ''' <summary>
    ''' Returns a safe single-line diagnostic log string containing tokens only
    ''' (never raw user file paths, sealed container names, raw English messages, or secrets).
    ''' </summary>
    Public Function FormatSafeDiagnosticLog() As String
        Dim verbToken As String = FileEngineFallbackPolicy.SanitizeDiagnosticToken(Command, "unknown")
        Dim reasonToken As String = FileEngineFallbackPolicy.SanitizeDiagnosticToken(Reason, "none")
        Return "verb=" & verbToken &
               " fallback=" & FallbackKind.ToString() &
               " outcome=" & OutcomeKind.ToString() &
               " exit=" & ProcessExitCode.ToString(CultureInfo.InvariantCulture) &
               " reason=" & reasonToken
    End Function

End Class

''' <summary>
''' Exact fallback boundary matrix, structured error parser, and safe diagnostic token helper
''' per WINDOWS-FILE-ENGINE v0.1 rules 14-18.
''' </summary>
Public NotInheritable Class FileEngineFallbackPolicy

    Private Sub New()
    End Sub

    Public Shared Function ShouldTriggerFallback(kind As FileEngineFallbackKind) As Boolean
        Select Case kind
            Case FileEngineFallbackKind.Disabled,
                 FileEngineFallbackKind.MissingExecutable,
                 FileEngineFallbackKind.MissingCarriedMarker,
                 FileEngineFallbackKind.BlockedOrQuarantined,
                 FileEngineFallbackKind.StartFailed,
                 FileEngineFallbackKind.UnsupportedVerbOrOption,
                 FileEngineFallbackKind.InvalidOutput,
                 FileEngineFallbackKind.EngineCrashBeforeMutation
                Return True
            Case Else
                Return False
        End Select
    End Function

    Public Shared Function IsNeverFallbackOperationalOutcome(
        exitCode As Integer,
        reason As String,
        Optional status As String = "") As Boolean

        Dim r As String = If(reason, "").Trim().ToLowerInvariant()
        Dim s As String = If(status, "").Trim().ToLowerInvariant()

        If r = "unknown-verb" OrElse r = "unsupported-option" OrElse r = "unsupported-verb" Then
            Return False
        End If

        Select Case r
            Case "target-missing", "not-found", "file-in-use", "locked", "sharing-violation",
                 "volume-full", "no-space", "disk-full", "fill-insufficient-space",
                 "test-insufficient-space", "container-insufficient-space",
                 "access-denied", "permission", "permission-denied", "protected-target", "needs-person",
                 "exists", "destination-exists", "conflict", "cancelled", "stopped",
                 "credential-or-tamper", "damaged", "unsupported", "transport-unavailable",
                 "container-busy", "bad-argument", "invalid-path", "needs-confirmation",
                 "backup-source-refused", "backup-destination-refused", "backup-incomplete",
                 "file-changed", "destination-name", "compare-differs", "incomplete"
                Return True
        End Select

        If s = "stopped" Then Return True

        If exitCode = 1 OrElse exitCode = 2 OrElse
           (exitCode >= 10 AndAlso exitCode <= 16) OrElse
           (exitCode >= 20 AndAlso exitCode <= 24) Then
            Return True
        End If

        Return False
    End Function

    Public Shared Function SanitizeDiagnosticToken(raw As String, Optional fallback As String = "unknown") As String
        If String.IsNullOrWhiteSpace(raw) Then Return fallback
        Dim trimmed As String = raw.Trim()
        If trimmed.IndexOf("\"c) >= 0 OrElse
           trimmed.IndexOf("/"c) >= 0 OrElse
           trimmed.IndexOf(":"c) >= 0 OrElse
           trimmed.IndexOf(" "c) >= 0 OrElse
           trimmed.IndexOf(ChrW(9)) >= 0 OrElse
           trimmed.IndexOf(ChrW(10)) >= 0 OrElse
           trimmed.IndexOf(ChrW(13)) >= 0 Then
            Return fallback
        End If
        Dim sb As New StringBuilder(trimmed.Length)
        For i As Integer = 0 To trimmed.Length - 1
            Dim ch As Char = trimmed(i)
            If (ch >= "A"c AndAlso ch <= "Z"c) OrElse
               (ch >= "a"c AndAlso ch <= "z"c) OrElse
               (ch >= "0"c AndAlso ch <= "9"c) OrElse
               ch = "."c OrElse ch = "_"c OrElse ch = "-"c Then
                sb.Append(ch)
            Else
                Return fallback
            End If
        Next
        If sb.Length = 0 Then Return fallback
        Return sb.ToString()
    End Function

    Public Shared Function CreateFallbackResult(
        fallbackKind As FileEngineFallbackKind,
        diagnosticToken As String,
        Optional verbHint As String = "",
        Optional stopRequested As Boolean = False) As FileEngineExecutionResult

        Dim trigger As Boolean = ShouldTriggerFallback(fallbackKind)
        Dim safeToken As String = SanitizeDiagnosticToken(diagnosticToken, fallbackKind.ToString())
        Return New FileEngineExecutionResult With {
            .Started = False,
            .UsableAnswer = False,
            .Succeeded = False,
            .ShouldFallback = trigger,
            .FallbackKind = fallbackKind,
            .OutcomeKind = If(trigger, FileEngineOutcomeKind.FallbackRequired, FileEngineOutcomeKind.OperationalFailure),
            .Command = SanitizeDiagnosticToken(verbHint, ""),
            .StopRequested = stopRequested,
            .DiagnosticToken = safeToken
        }
    End Function

    Public Shared Function ClassifyOutcome(
        processExitCode As Integer,
        stdout As String,
        Optional events As IReadOnlyList(Of FileEngineEvent) = Nothing,
        Optional stopRequested As Boolean = False,
        Optional mutatedBeforeCrash As Boolean = False,
        Optional fallbackOverride As FileEngineFallbackKind = FileEngineFallbackKind.None,
        Optional verbHint As String = "") As FileEngineExecutionResult

        If fallbackOverride <> FileEngineFallbackKind.None Then
            Return CreateFallbackResult(fallbackOverride, fallbackOverride.ToString(), verbHint, stopRequested)
        End If

        Dim eventList As IReadOnlyList(Of FileEngineEvent) = If(events, Array.Empty(Of FileEngineEvent)())
        Dim eventResult As FileEngineEvent = Nothing
        Dim eventDefect As Boolean = False
        Dim eventReason As String = ""
        For i As Integer = 0 To eventList.Count - 1
            Dim e As FileEngineEvent = eventList(i)
            If e Is Nothing Then Continue For
            If e.Kind = FileEngineEventKind.Result Then
                eventResult = e
                If e.Verdict = FileEngineVerdict.Failed Then eventDefect = True
            ElseIf e.Kind = FileEngineEventKind.Finding Then
                If Not String.IsNullOrWhiteSpace(e.Reason) Then
                    Dim fr As String = e.Reason.Trim().ToLowerInvariant()
                    If eventReason.Length = 0 AndAlso String.Equals(e.FindingType, "error", StringComparison.OrdinalIgnoreCase) Then
                        eventReason = fr
                    End If
                    If String.Equals(e.FindingType, "error", StringComparison.OrdinalIgnoreCase) AndAlso
                       (fr = "credential-or-tamper" OrElse fr = "damaged" OrElse fr = "defect" OrElse fr = "compare-differs") Then
                        eventDefect = True
                    End If
                End If
            End If
        Next

        Dim jsonText As String = FileEngineJson.ExtractLastJsonObject(stdout)
        If jsonText.Length = 0 Then
            If eventResult IsNot Nothing Then
                Dim evVerdict As FileEngineVerdict = FileEngineEventTailer.JudgeOutcome(
                    processExitCode,
                    eventResult,
                    refusedSchema:=False,
                    stopRequested:=stopRequested,
                    isRevealVerb:=String.Equals(If(verbHint, "").Trim(), "reveal", StringComparison.OrdinalIgnoreCase))
                Dim evRes As New FileEngineExecutionResult With {
                    .Started = True,
                    .UsableAnswer = True,
                    .ProcessExitCode = processExitCode,
                    .Command = If(verbHint, "").Trim(),
                    .Verdict = evVerdict,
                    .VerdictRaw = eventResult.VerdictRaw,
                    .Reason = eventReason,
                    .Counts = BuildCountsFromMap(eventResult.Numbers, 0L, 0L),
                    .Events = eventList,
                    .StopRequested = stopRequested
                }
                If eventDefect OrElse evVerdict = FileEngineVerdict.Failed Then
                    evRes.Succeeded = False
                    evRes.ShouldFallback = False
                    evRes.OutcomeKind = ClassifyOperationalOutcome(processExitCode, eventReason, "failed", evRes.Counts, False, False)
                    evRes.DiagnosticToken = SanitizeDiagnosticToken(eventReason, "defect")
                    Return evRes
                End If
                If evVerdict = FileEngineVerdict.Stopped Then
                    evRes.Succeeded = False
                    evRes.ShouldFallback = False
                    evRes.OutcomeKind = FileEngineOutcomeKind.Stopped
                    evRes.DiagnosticToken = "stopped"
                    Return evRes
                End If
                If (evVerdict = FileEngineVerdict.Done OrElse evVerdict = FileEngineVerdict.Passed) AndAlso processExitCode = 0 Then
                    evRes.Succeeded = True
                    evRes.ShouldFallback = False
                    evRes.OutcomeKind = FileEngineOutcomeKind.Succeeded
                    evRes.DiagnosticToken = "ok"
                    Return evRes
                End If
            End If

            If String.IsNullOrWhiteSpace(stdout) Then
                If Not mutatedBeforeCrash Then
                    Return New FileEngineExecutionResult With {
                        .Started = True,
                        .UsableAnswer = False,
                        .Succeeded = False,
                        .ShouldFallback = True,
                        .FallbackKind = FileEngineFallbackKind.EngineCrashBeforeMutation,
                        .OutcomeKind = FileEngineOutcomeKind.FallbackRequired,
                        .ProcessExitCode = processExitCode,
                        .Command = If(verbHint, "").Trim(),
                        .Events = eventList,
                        .StopRequested = stopRequested,
                        .DiagnosticToken = "engine-crash-before-mutation"
                    }
                End If
                Return New FileEngineExecutionResult With {
                    .Started = True,
                    .UsableAnswer = False,
                    .Succeeded = False,
                    .ShouldFallback = False,
                    .FallbackKind = FileEngineFallbackKind.None,
                    .OutcomeKind = FileEngineOutcomeKind.OperationalFailure,
                    .ProcessExitCode = processExitCode,
                    .Command = If(verbHint, "").Trim(),
                    .Events = eventList,
                    .StopRequested = stopRequested,
                    .DiagnosticToken = "engine-crash-after-mutation"
                }
            End If

            Return New FileEngineExecutionResult With {
                .Started = True,
                .UsableAnswer = False,
                .Succeeded = False,
                .ShouldFallback = True,
                .FallbackKind = FileEngineFallbackKind.InvalidOutput,
                .OutcomeKind = FileEngineOutcomeKind.FallbackRequired,
                .ProcessExitCode = processExitCode,
                .Command = If(verbHint, "").Trim(),
                .Events = eventList,
                .StopRequested = stopRequested,
                .DiagnosticToken = "invalid-output"
            }
        End If

        Dim root As Dictionary(Of String, Object) = Nothing
        If Not FileEngineJson.TryDeserializeDictionary(jsonText, root) Then
            Return New FileEngineExecutionResult With {
                .Started = True,
                .UsableAnswer = False,
                .Succeeded = False,
                .ShouldFallback = True,
                .FallbackKind = FileEngineFallbackKind.InvalidOutput,
                .OutcomeKind = FileEngineOutcomeKind.FallbackRequired,
                .ProcessExitCode = processExitCode,
                .Command = If(verbHint, "").Trim(),
                .Events = eventList,
                .StopRequested = stopRequested,
                .DiagnosticToken = "invalid-json"
            }
        End If

        Return ClassifyEnvelopeDictionary(root, processExitCode, eventList, stopRequested, verbHint, requireProcessExitMatch:=True)
    End Function

    Friend Shared Function ClassifyEnvelopeDictionary(
        root As Dictionary(Of String, Object),
        processExitCode As Integer,
        events As IReadOnlyList(Of FileEngineEvent),
        stopRequested As Boolean,
        verbHint As String,
        Optional requireProcessExitMatch As Boolean = True) As FileEngineExecutionResult

        Dim eventList As IReadOnlyList(Of FileEngineEvent) = If(events, Array.Empty(Of FileEngineEvent)())
        Dim eventResult As FileEngineEvent = Nothing
        Dim eventDefect As Boolean = False
        Dim eventReason As String = ""
        For i As Integer = 0 To eventList.Count - 1
            Dim e As FileEngineEvent = eventList(i)
            If e Is Nothing Then Continue For
            If e.Kind = FileEngineEventKind.Result Then
                eventResult = e
                If e.Verdict = FileEngineVerdict.Failed Then eventDefect = True
            ElseIf e.Kind = FileEngineEventKind.Finding Then
                If Not String.IsNullOrWhiteSpace(e.Reason) Then
                    Dim fr As String = e.Reason.Trim().ToLowerInvariant()
                    If eventReason.Length = 0 AndAlso String.Equals(e.FindingType, "error", StringComparison.OrdinalIgnoreCase) Then
                        eventReason = fr
                    End If
                    If String.Equals(e.FindingType, "error", StringComparison.OrdinalIgnoreCase) AndAlso
                       (fr = "credential-or-tamper" OrElse fr = "damaged" OrElse fr = "defect" OrElse fr = "compare-differs") Then
                        eventDefect = True
                    End If
                End If
            End If
        Next

        If root Is Nothing Then
            Return New FileEngineExecutionResult With {
                .Started = True,
                .UsableAnswer = False,
                .Succeeded = False,
                .ShouldFallback = True,
                .FallbackKind = FileEngineFallbackKind.InvalidOutput,
                .OutcomeKind = FileEngineOutcomeKind.FallbackRequired,
                .ProcessExitCode = processExitCode,
                .Command = If(verbHint, "").Trim(),
                .Events = eventList,
                .StopRequested = stopRequested,
                .DiagnosticToken = "invalid-json"
            }
        End If

        Dim jsonExit As Integer
        Dim hasJsonExit As Boolean = FileEngineJson.TryGetInt32(root, "exitCode", jsonExit)
        Dim effectiveExitCode As Integer = If(requireProcessExitMatch, processExitCode, If(hasJsonExit, jsonExit, -1))
        Dim command As String = FileEngineJson.GetString(root, "command", If(verbHint, "").Trim())
        Dim status As String = FileEngineJson.GetString(root, "status")
        Dim verdictRaw As String = FileEngineJson.GetString(root, "verdict")
        Dim verdict As FileEngineVerdict = FileEngineEventStreamParser.ParseVerdict(verdictRaw)
        Dim reason As String = FileEngineJson.GetString(root, "reason")
        If reason.Length = 0 AndAlso eventReason.Length > 0 Then
            reason = eventReason
        End If
        Dim rawMessage As String = FileEngineJson.GetString(root, "message")

        Dim dataObj As Dictionary(Of String, Object) = FileEngineJson.GetObject(root, "data")
        Dim dataReadOnly As IReadOnlyDictionary(Of String, Object) =
            If(dataObj IsNot Nothing,
               New ReadOnlyDictionary(Of String, Object)(dataObj),
               New ReadOnlyDictionary(Of String, Object)(New Dictionary(Of String, Object)(StringComparer.Ordinal)))

        Dim clashList As List(Of FileEngineItemIssue) = ParseIssueList(root, dataObj, "clashList", "clash")
        Dim failedList As List(Of FileEngineItemIssue) = ParseIssueList(root, dataObj, "failedList", "failed")
        Dim numbersMap As Dictionary(Of String, Long) = ExtractNumbers(root, dataObj, eventResult)
        Dim counts As FileEngineCounts = BuildCountsFromMap(numbersMap, CLng(clashList.Count), CLng(failedList.Count))

        Dim undoAvailable As Boolean = FileEngineJson.GetBoolean(root, "undoAvailable", False)
        Dim undoRunId As Long = 0L
        FileEngineJson.TryGetInt64(root, "undoRunId", undoRunId)
        Dim undoStorage As String = ""

        Dim undoObj As Dictionary(Of String, Object) = FileEngineJson.GetObject(root, "undo")
        If undoObj IsNot Nothing Then
            If Not undoAvailable Then undoAvailable = FileEngineJson.GetBoolean(undoObj, "available", False)
            undoStorage = FileEngineJson.GetString(undoObj, "storage")
            Dim nestedRunId As Long
            If FileEngineJson.TryGetInt64(undoObj, "runId", nestedRunId) AndAlso nestedRunId > 0L Then
                undoRunId = nestedRunId
            End If
        End If
        If dataObj IsNot Nothing Then
            If Not undoAvailable Then undoAvailable = FileEngineJson.GetBoolean(dataObj, "undoAvailable", False)
            If undoRunId <= 0L Then
                Dim dataUndoId As Long
                If FileEngineJson.TryGetInt64(dataObj, "undoRunId", dataUndoId) AndAlso dataUndoId > 0L Then
                    undoRunId = dataUndoId
                ElseIf FileEngineJson.TryGetInt64(dataObj, "runId", dataUndoId) AndAlso dataUndoId > 0L Then
                    undoRunId = dataUndoId
                End If
            End If
            If undoStorage.Length = 0 Then undoStorage = FileEngineJson.GetString(dataObj, "storage")
        End If
        If undoRunId <= 0L Then
            Dim numRunId As Long
            If numbersMap.TryGetValue("runId", numRunId) AndAlso numRunId > 0L Then
                undoRunId = numRunId
            End If
        End If

        Dim res As New FileEngineExecutionResult With {
            .Started = True,
            .ProcessExitCode = effectiveExitCode,
            .JsonExitCode = If(hasJsonExit, CType(jsonExit, Integer?), Nothing),
            .Command = command,
            .Status = status,
            .Verdict = verdict,
            .VerdictRaw = verdictRaw,
            .Reason = reason,
            .RawMessage = rawMessage,
            .UndoAvailable = undoAvailable,
            .UndoRunId = undoRunId,
            .UndoStorage = undoStorage,
            .Counts = counts,
            .ClashList = clashList.AsReadOnly(),
            .FailedList = failedList.AsReadOnly(),
            .Data = dataReadOnly,
            .Events = eventList,
            .StopRequested = stopRequested
        }

        ' Validate exitCode parity and envelope completeness.
        If Not hasJsonExit OrElse (requireProcessExitMatch AndAlso jsonExit <> processExitCode) OrElse status.Length = 0 OrElse verdictRaw.Length = 0 Then
            res.UsableAnswer = False
            res.Succeeded = False
            res.ShouldFallback = True
            res.FallbackKind = FileEngineFallbackKind.InvalidOutput
            res.OutcomeKind = FileEngineOutcomeKind.FallbackRequired
            res.DiagnosticToken = "invalid-envelope"
            Return res
        End If

        res.UsableAnswer = True

        Dim lowerReason As String = reason.Trim().ToLowerInvariant()
        If lowerReason = "unknown-verb" OrElse lowerReason = "unsupported-verb" OrElse lowerReason = "unsupported-option" Then
            res.Succeeded = False
            res.ShouldFallback = True
            res.FallbackKind = FileEngineFallbackKind.UnsupportedVerbOrOption
            res.OutcomeKind = FileEngineOutcomeKind.FallbackRequired
            res.DiagnosticToken = SanitizeDiagnosticToken(lowerReason, "unsupported-verb")
            Return res
        End If

        ' Rule 15: a defect recorded before a stop outranks the stop.
        If eventDefect AndAlso (effectiveExitCode = 1 OrElse effectiveExitCode = 20 OrElse effectiveExitCode = 21 OrElse verdict = FileEngineVerdict.Failed) Then
            res.Verdict = FileEngineVerdict.Failed
            res.Succeeded = False
            res.ShouldFallback = False
            res.OutcomeKind = ClassifyOperationalOutcome(effectiveExitCode, reason, "failed", counts, eventDefect, False)
            res.DiagnosticToken = SanitizeDiagnosticToken(reason, "defect")
            Return res
        End If

        If effectiveExitCode = 0 AndAlso
           (String.Equals(status, "done", StringComparison.OrdinalIgnoreCase) OrElse
            String.Equals(status, "accepted", StringComparison.OrdinalIgnoreCase)) Then
            If clashList.Count > 0 OrElse failedList.Count > 0 OrElse counts.FailedFiles > 0L Then
                res.Succeeded = False
                res.ShouldFallback = False
                res.OutcomeKind = FileEngineOutcomeKind.PartialFailure
                res.DiagnosticToken = SanitizeDiagnosticToken(reason, "partial-failure")
                Return res
            End If
            res.Succeeded = True
            res.ShouldFallback = False
            res.OutcomeKind = FileEngineOutcomeKind.Succeeded
            res.DiagnosticToken = "ok"
            Return res
        End If

        res.Succeeded = False
        res.ShouldFallback = False
        res.OutcomeKind = ClassifyOperationalOutcome(effectiveExitCode, reason, status, counts, eventDefect, stopRequested)
        res.DiagnosticToken = SanitizeDiagnosticToken(reason, res.OutcomeKind.ToString().ToLowerInvariant())
        Return res
    End Function

    Public Shared Function ClassifyUndoResult(runId As Long, execResult As FileEngineExecutionResult) As FileEngineUndoResult
        Dim result As New FileEngineUndoResult With {
            .RunId = runId,
            .RawResult = execResult
        }
        If execResult Is Nothing Then
            result.Outcome = FileEngineUndoOutcomeKind.FallbackRequired
            result.FallbackKind = FileEngineFallbackKind.MissingExecutable
            result.ShouldFallback = True
            result.DiagnosticToken = "no-result"
            Return result
        End If

        If execResult.ShouldFallback Then
            result.Outcome = FileEngineUndoOutcomeKind.FallbackRequired
            result.FallbackKind = execResult.FallbackKind
            result.ShouldFallback = True
            result.DiagnosticToken = execResult.DiagnosticToken
            Return result
        End If

        Dim nums As IReadOnlyDictionary(Of String, Long) = execResult.Counts.AllNumbers
        result.Restored = ReadFirstLong(nums, "restoredCount", "Restored", "restored")
        result.Conflict = ReadFirstLong(nums, "conflictCount", "Conflict", "conflict")
        result.Lost = ReadFirstLong(nums, "lostCount", "Lost", "lost")
        result.Failed = ReadFirstLong(nums, "failedCount", "Failed", "failed")

        If execResult.Succeeded Then
            If result.Conflict > 0L Then
                result.Outcome = FileEngineUndoOutcomeKind.Conflict
            ElseIf result.Lost > 0L AndAlso result.Restored = 0L Then
                result.Outcome = FileEngineUndoOutcomeKind.Lost
            Else
                result.Outcome = FileEngineUndoOutcomeKind.Restored
            End If
            result.DiagnosticToken = result.Outcome.ToString().ToLowerInvariant()
            Return result
        End If

        If result.Conflict > 0L Then
            result.Outcome = FileEngineUndoOutcomeKind.Conflict
        ElseIf result.Lost > 0L AndAlso result.Failed = 0L Then
            result.Outcome = FileEngineUndoOutcomeKind.Lost
        ElseIf execResult.OutcomeKind = FileEngineOutcomeKind.TargetMissing Then
            result.Outcome = FileEngineUndoOutcomeKind.Lost
        Else
            result.Outcome = FileEngineUndoOutcomeKind.Failed
        End If
        result.DiagnosticToken = SanitizeDiagnosticToken(execResult.Reason, result.Outcome.ToString().ToLowerInvariant())
        Return result
    End Function

    Public Shared Function ParseHoldersResult(execResult As FileEngineExecutionResult) As FileEngineHoldersResult
        Dim parsed As New FileEngineHoldersResult()
        If execResult Is Nothing Then
            parsed.ShouldFallback = True
            parsed.FallbackKind = FileEngineFallbackKind.MissingExecutable
            parsed.DiagnosticToken = "no-result"
            Return parsed
        End If

        If execResult.ShouldFallback Then
            parsed.ShouldFallback = True
            parsed.FallbackKind = execResult.FallbackKind
            parsed.DiagnosticToken = execResult.DiagnosticToken
            Return parsed
        End If

        parsed.Succeeded = execResult.Succeeded
        parsed.DiagnosticToken = execResult.DiagnosticToken

        Dim nums As IReadOnlyDictionary(Of String, Long) = execResult.Counts.AllNumbers
        parsed.CheckedFiles = ReadFirstLong(nums, "checkedFiles", "files")
        parsed.HolderCount = ReadFirstLong(nums, "holderCount")

        Dim entries As New List(Of FileEngineHolderEntry)()
        If execResult.Data IsNot Nothing Then
            Dim dataDict As New Dictionary(Of String, Object)(StringComparer.OrdinalIgnoreCase)
            For Each kv As KeyValuePair(Of String, Object) In execResult.Data
                dataDict(kv.Key) = kv.Value
            Next
            parsed.Incomplete = FileEngineJson.GetBoolean(dataDict, "incomplete", False)
            parsed.Truncated = FileEngineJson.GetBoolean(dataDict, "truncated", False)
            If parsed.CheckedFiles = 0L Then
                Dim filesCount As Long
                If FileEngineJson.TryGetInt64(dataDict, "files", filesCount) Then parsed.CheckedFiles = filesCount
            End If

            Dim arr As Object() = FileEngineJson.GetArray(dataDict, "holders")
            For Each rawItem As Object In arr
                Dim itemDict As Dictionary(Of String, Object) = TryCast(rawItem, Dictionary(Of String, Object))
                If itemDict Is Nothing Then Continue For
                Dim pid As Integer
                If Not FileEngineJson.TryGetInt32(itemDict, "pid", pid) Then
                    FileEngineJson.TryGetInt32(itemDict, "processId", pid)
                End If
                Dim procName As String = FileEngineJson.GetString(itemDict, "name")
                If procName.Length = 0 Then procName = FileEngineJson.GetString(itemDict, "processName")
                Dim exePath As String = FileEngineJson.GetString(itemDict, "exe")
                If exePath.Length = 0 Then exePath = FileEngineJson.GetString(itemDict, "path")
                Dim filePath As String = FileEngineJson.GetString(itemDict, "file")
                entries.Add(New FileEngineHolderEntry With {
                    .ProcessId = pid,
                    .ProcessName = procName,
                    .ExecutablePath = exePath,
                    .FilePath = filePath
                })
            Next
            If parsed.HolderCount = 0L AndAlso entries.Count > 0 Then
                parsed.HolderCount = CLng(entries.Count)
            End If
        End If
        parsed.Holders = entries.AsReadOnly()
        Return parsed
    End Function

    Private Shared Function ClassifyOperationalOutcome(
        exitCode As Integer,
        reason As String,
        status As String,
        counts As FileEngineCounts,
        recordedDefect As Boolean,
        stopRequested As Boolean) As FileEngineOutcomeKind

        Dim r As String = If(reason, "").Trim().ToLowerInvariant()
        Dim s As String = If(status, "").Trim().ToLowerInvariant()

        If recordedDefect AndAlso (exitCode = 1 OrElse exitCode = 20 OrElse exitCode = 21) Then
            If exitCode = 20 OrElse exitCode = 21 Then Return FileEngineOutcomeKind.ContainerError
            Return FileEngineOutcomeKind.OperationalFailure
        End If

        If r = "file-in-use" OrElse r = "locked" OrElse r = "sharing-violation" Then
            Return FileEngineOutcomeKind.FileInUse
        End If
        If r = "container-busy" OrElse exitCode = 24 Then
            Return FileEngineOutcomeKind.ContainerBusy
        End If
        If exitCode >= 20 AndAlso exitCode <= 23 Then
            Return FileEngineOutcomeKind.ContainerError
        End If
        If (exitCode = 16 OrElse s = "stopped" OrElse r = "cancelled" OrElse r = "stopped" OrElse stopRequested) AndAlso Not recordedDefect Then
            Return FileEngineOutcomeKind.Stopped
        End If
        If r = "volume-full" OrElse r = "no-space" OrElse r = "disk-full" OrElse
           r = "fill-insufficient-space" OrElse r = "test-insufficient-space" OrElse
           r = "container-insufficient-space" OrElse exitCode = 13 Then
            Return FileEngineOutcomeKind.VolumeFull
        End If
        If r = "access-denied" OrElse r = "permission" OrElse r = "permission-denied" OrElse r = "protected-target" OrElse r = "needs-person" OrElse exitCode = 12 Then
            Return FileEngineOutcomeKind.AccessDenied
        End If
        If r = "exists" OrElse r = "destination-exists" OrElse r = "conflict" Then
            Return FileEngineOutcomeKind.AlreadyExists
        End If
        If r = "target-missing" OrElse r = "not-found" OrElse exitCode = 11 Then
            Return FileEngineOutcomeKind.TargetMissing
        End If
        If r = "bad-argument" OrElse r = "invalid-path" OrElse r = "needs-confirmation" OrElse
           r = "backup-source-refused" OrElse r = "backup-destination-refused" OrElse exitCode = 10 Then
            Return FileEngineOutcomeKind.BadArgument
        End If
        If exitCode = 14 OrElse exitCode = 15 Then
            Return FileEngineOutcomeKind.IoOrNetworkError
        End If
        If counts IsNot Nothing AndAlso
           (counts.ClashCount > 0L OrElse counts.FailedListCount > 0L OrElse counts.FailedFiles > 0L) Then
            Return FileEngineOutcomeKind.PartialFailure
        End If
        Return FileEngineOutcomeKind.OperationalFailure
    End Function

    Private Shared Function ParseIssueList(
        root As Dictionary(Of String, Object),
        dataObj As Dictionary(Of String, Object),
        key As String,
        kind As String) As List(Of FileEngineItemIssue)

        Dim list As New List(Of FileEngineItemIssue)()
        Dim rawArr As Object() = FileEngineJson.GetArray(root, key)
        If rawArr.Length = 0 AndAlso dataObj IsNot Nothing Then
            rawArr = FileEngineJson.GetArray(dataObj, key)
        End If
        For Each item As Object In rawArr
            Dim text As String = TryCast(item, String)
            If text IsNot Nothing Then
                If text.Length > 0 Then
                    list.Add(New FileEngineItemIssue With {
                        .Kind = kind,
                        .Path = text
                    })
                End If
                Continue For
            End If
            Dim dict As Dictionary(Of String, Object) = TryCast(item, Dictionary(Of String, Object))
            If dict IsNot Nothing Then
                Dim p As String = FileEngineJson.GetString(dict, "path")
                If p.Length = 0 Then p = FileEngineJson.GetString(dict, "source")
                If p.Length = 0 Then p = FileEngineJson.GetString(dict, "file")
                Dim t As String = FileEngineJson.GetString(dict, "target")
                If t.Length = 0 Then t = FileEngineJson.GetString(dict, "destination")
                Dim r As String = FileEngineJson.GetString(dict, "reason")
                list.Add(New FileEngineItemIssue With {
                    .Kind = kind,
                    .Path = p,
                    .TargetPath = t,
                    .Reason = r
                })
            End If
        Next
        Return list
    End Function

    Private Shared Function ExtractNumbers(
        root As Dictionary(Of String, Object),
        dataObj As Dictionary(Of String, Object),
        eventResult As FileEngineEvent) As Dictionary(Of String, Long)

        Dim map As New Dictionary(Of String, Long)(StringComparer.Ordinal)
        If eventResult IsNot Nothing AndAlso eventResult.Numbers IsNot Nothing Then
            For Each kv As KeyValuePair(Of String, Long) In eventResult.Numbers
                map(kv.Key) = kv.Value
            Next
        End If
        ReadNumericBag(FileEngineJson.GetObject(root, "numbers"), map)
        ReadNumericBag(FileEngineJson.GetObject(root, "counts"), map)
        If dataObj IsNot Nothing Then
            ReadNumericBag(FileEngineJson.GetObject(dataObj, "numbers"), map)
            ReadNumericBag(FileEngineJson.GetObject(dataObj, "counts"), map)
        End If
        Return map
    End Function

    Private Shared Sub ReadNumericBag(bag As Dictionary(Of String, Object), target As Dictionary(Of String, Long))
        If bag Is Nothing Then Return
        For Each kv As KeyValuePair(Of String, Object) In bag
            Dim value As Long
            If FileEngineJson.TryGetInt64(bag, kv.Key, value) Then
                target(kv.Key) = value
            End If
        Next
    End Sub

    Private Shared Function BuildCountsFromMap(
        map As IReadOnlyDictionary(Of String, Long),
        clashCount As Long,
        failedListCount As Long) As FileEngineCounts

        Dim copy As New Dictionary(Of String, Long)(StringComparer.Ordinal)
        If map IsNot Nothing Then
            For Each kv As KeyValuePair(Of String, Long) In map
                copy(kv.Key) = kv.Value
            Next
        End If
        Return New FileEngineCounts With {
            .CopiedFiles = ReadFirstLong(copy, "copiedFiles"),
            .CopiedBytes = ReadFirstLong(copy, "copiedBytes"),
            .MovedFiles = ReadFirstLong(copy, "movedFiles"),
            .MovedBytes = ReadFirstLong(copy, "movedBytes"),
            .DeletedFiles = ReadFirstLong(copy, "deletedFiles"),
            .AlreadyThereFiles = ReadFirstLong(copy, "alreadyThereFiles"),
            .ReplacedFiles = ReadFirstLong(copy, "replacedFiles"),
            .KeptFiles = ReadFirstLong(copy, "keptFiles"),
            .FailedFiles = ReadFirstLong(copy, "failedFiles"),
            .SkippedFiles = ReadFirstLong(copy, "skippedFiles"),
            .DifferentFiles = ReadFirstLong(copy, "differentFiles"),
            .OnlyInSource = ReadFirstLong(copy, "onlyInSource"),
            .OnlyInTarget = ReadFirstLong(copy, "onlyInTarget"),
            .SameFiles = ReadFirstLong(copy, "sameFiles"),
            .ClashCount = clashCount,
            .FailedListCount = failedListCount,
            .AllNumbers = New ReadOnlyDictionary(Of String, Long)(copy)
        }
    End Function

    Private Shared Function ReadFirstLong(map As IReadOnlyDictionary(Of String, Long), ParamArray keys As String()) As Long
        If map Is Nothing OrElse keys Is Nothing Then Return 0L
        For i As Integer = 0 To keys.Length - 1
            Dim val As Long
            If map.TryGetValue(keys(i), val) Then Return val
        Next
        Return 0L
    End Function

End Class
