Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' WINDOWS-FILE-ENGINE v0.1 conformance case E3: exact fallback boundary matrix
''' and safe diagnostic token hygiene (rules 16 and 18).
''' </summary>
Public NotInheritable Class FileEngineFallbackMatrixTests

    <Theory>
    <InlineData(FileEngineFallbackKind.Disabled)>
    <InlineData(FileEngineFallbackKind.MissingExecutable)>
    <InlineData(FileEngineFallbackKind.MissingCarriedMarker)>
    <InlineData(FileEngineFallbackKind.BlockedOrQuarantined)>
    <InlineData(FileEngineFallbackKind.StartFailed)>
    <InlineData(FileEngineFallbackKind.UnsupportedVerbOrOption)>
    <InlineData(FileEngineFallbackKind.InvalidOutput)>
    <InlineData(FileEngineFallbackKind.EngineCrashBeforeMutation)>
    Public Sub EngineAndTransportFailuresTriggerFallback(kind As FileEngineFallbackKind)
        Assert.True(FileEngineFallbackPolicy.ShouldTriggerFallback(kind))

        Dim result As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            processExitCode:=-1,
            stdout:="",
            fallbackOverride:=kind,
            verbHint:="copy")

        Assert.True(result.ShouldFallback)
        Assert.Equal(kind, result.FallbackKind)
        Assert.Equal(FileEngineOutcomeKind.FallbackRequired, result.OutcomeKind)
        Assert.False(result.Succeeded)
    End Sub

    <Theory>
    <InlineData(11, "not-proven", "Not proven", "target-missing", FileEngineOutcomeKind.TargetMissing)>
    <InlineData(2, "not-proven", "Not proven", "file-in-use", FileEngineOutcomeKind.FileInUse)>
    <InlineData(13, "not-proven", "Not proven", "volume-full", FileEngineOutcomeKind.VolumeFull)>
    <InlineData(12, "refused", "Not proven", "access-denied", FileEngineOutcomeKind.AccessDenied)>
    <InlineData(12, "refused", "Not proven", "protected-target", FileEngineOutcomeKind.AccessDenied)>
    <InlineData(10, "refused", "Not proven", "exists", FileEngineOutcomeKind.AlreadyExists)>
    <InlineData(11, "failed", "Not proven", "exists", FileEngineOutcomeKind.AlreadyExists)>
    <InlineData(16, "stopped", "Stopped", "cancelled", FileEngineOutcomeKind.Stopped)>
    <InlineData(20, "failed", "Failed", "credential-or-tamper", FileEngineOutcomeKind.ContainerError)>
    <InlineData(21, "failed", "Failed", "damaged", FileEngineOutcomeKind.ContainerError)>
    <InlineData(22, "not-proven", "Not proven", "unsupported", FileEngineOutcomeKind.ContainerError)>
    <InlineData(23, "not-proven", "Not proven", "transport-unavailable", FileEngineOutcomeKind.ContainerError)>
    <InlineData(24, "not-proven", "Not proven", "container-busy", FileEngineOutcomeKind.ContainerBusy)>
    Public Sub StructuredOperationalOutcomesNeverTriggerFallback(
        exitCode As Integer,
        status As String,
        verdict As String,
        reason As String,
        expectedOutcome As FileEngineOutcomeKind)

        Assert.True(FileEngineFallbackPolicy.IsNeverFallbackOperationalOutcome(exitCode, reason, status))

        Dim json As String =
            "{""schemaVersion"":1,""command"":""copy"",""status"":""" & status & """," &
            """verdict"":""" & verdict & """,""exitCode"":" & exitCode.ToString(Globalization.CultureInfo.InvariantCulture) & "," &
            """reason"":""" & reason & """,""message"":""Raw English message C:\\Secret\\doc.txt p:mysecret""}"

        Dim result As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(exitCode, json)

        Assert.True(result.UsableAnswer)
        Assert.False(result.Succeeded)
        Assert.False(result.ShouldFallback)
        Assert.Equal(FileEngineFallbackKind.None, result.FallbackKind)
        Assert.Equal(expectedOutcome, result.OutcomeKind)
        Assert.Equal(exitCode, result.ProcessExitCode)
        Assert.Equal(reason, result.Reason)
    End Sub

    <Fact>
    Public Sub CrashBeforeMutationTriggersFallbackAndCrashAfterMutationDoesNot()
        Dim beforeMut As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            processExitCode:=-1073741819,
            stdout:="",
            mutatedBeforeCrash:=False,
            verbHint:="copy")
        Assert.True(beforeMut.ShouldFallback)
        Assert.Equal(FileEngineFallbackKind.EngineCrashBeforeMutation, beforeMut.FallbackKind)

        Dim afterMut As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            processExitCode:=-1073741819,
            stdout:="",
            mutatedBeforeCrash:=True,
            verbHint:="copy")
        Assert.False(afterMut.ShouldFallback)
        Assert.Equal(FileEngineFallbackKind.None, afterMut.FallbackKind)
        Assert.Equal(FileEngineOutcomeKind.OperationalFailure, afterMut.OutcomeKind)
    End Sub

    <Fact>
    Public Sub InvalidJsonAndExitCodeMismatchTriggerInvalidOutputFallback()
        Dim badJson As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(0, "not-json-at-all")
        Assert.True(badJson.ShouldFallback)
        Assert.Equal(FileEngineFallbackKind.InvalidOutput, badJson.FallbackKind)

        Dim mismatch As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            1,
            "{""schemaVersion"":1,""command"":""copy"",""status"":""done"",""verdict"":""Done"",""exitCode"":0}")
        Assert.True(mismatch.ShouldFallback)
        Assert.Equal(FileEngineFallbackKind.InvalidOutput, mismatch.FallbackKind)

        Dim unknownVerb As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(
            10,
            "{""schemaVersion"":1,""command"":""future"",""status"":""refused"",""verdict"":""Not proven"",""exitCode"":10,""reason"":""unknown-verb""}")
        Assert.True(unknownVerb.ShouldFallback)
        Assert.Equal(FileEngineFallbackKind.UnsupportedVerbOrOption, unknownVerb.FallbackKind)
    End Sub

    <Fact>
    Public Sub SafeDiagnosticLogNeverLeaksRawMessagePathsOrSecrets()
        Dim json As String =
            "{""schemaVersion"":1,""command"":""secure"",""status"":""failed"",""verdict"":""Failed"",""exitCode"":20," &
            """reason"":""credential-or-tamper"",""message"":""Wrong password for C:\\Users\\owner\\vault.fd-sec p:topsecret""}"

        Dim result As FileEngineExecutionResult = FileEngineFallbackPolicy.ClassifyOutcome(20, json)
        Dim logLine As String = result.FormatSafeDiagnosticLog()

        Assert.DoesNotContain("Wrong password", logLine)
        Assert.DoesNotContain("vault.fd-sec", logLine)
        Assert.DoesNotContain("topsecret", logLine)
        Assert.DoesNotContain("\", logLine)
        Assert.Contains("verb=secure", logLine)
        Assert.Contains("exit=20", logLine)
        Assert.Contains("reason=credential-or-tamper", logLine)

        ' Path-like input must be sanitized out.
        Assert.Equal("fallback", FileEngineFallbackPolicy.SanitizeDiagnosticToken("C:\Secret\file.txt", "fallback"))
        Assert.Equal("fallback", FileEngineFallbackPolicy.SanitizeDiagnosticToken("has space token", "fallback"))
        Assert.Equal("file-in-use", FileEngineFallbackPolicy.SanitizeDiagnosticToken("file-in-use", "fallback"))
    End Sub

End Class
