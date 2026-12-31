Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Globalization
Imports System.Threading
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' WINDOWS-FILE-ENGINE v0.3 conformance case E3, the Controlled Folder Access part of rule 16. The block mode
''' is injected; no test reads or writes the machine's Defender settings.
''' </summary>
Public NotInheritable Class FileEngineControlledFolderAccessTests

    Private Shared Function Envelope(exitCode As Integer, reason As String,
                                     Optional verdict As String = "Not proven",
                                     Optional status As String = "not-proven",
                                     Optional extra As String = "") As String
        Return "{""schemaVersion"":1,""command"":""copy"",""status"":""" & status & """,""verdict"":""" & verdict &
            """,""exitCode"":" & exitCode.ToString(CultureInfo.InvariantCulture) &
            ",""reason"":""" & reason & """" & extra & "}"
    End Function

    Private Shared Function Options(sourceSeen As Boolean, blockMode As Boolean) As FileEngineRunOptions
        Return New FileEngineRunOptions With {
            .OperationName = "copy",
            .SourceSeen = sourceSeen,
            .ControlledFolderAccessProbe = Function() blockMode
        }
    End Function

    Private Shared Function Classify(exitCode As Integer, json As String, opts As FileEngineRunOptions) As FileEngineExecutionResult
        Return FileEngineControlledFolderAccess.Apply(FileEngineFallbackPolicy.ClassifyOutcome(exitCode, json), opts)
    End Function

    Private Shared Sub AssertFallback(result As FileEngineExecutionResult)
        Assert.True(result.ShouldFallback)
        Assert.False(result.Succeeded)
        Assert.Equal(FileEngineFallbackKind.BlockedOrQuarantined, result.FallbackKind)
        Assert.Equal(FileEngineOutcomeKind.FallbackRequired, result.OutcomeKind)
    End Sub

    Private Shared Sub AssertNoFallback(result As FileEngineExecutionResult)
        Assert.False(result.ShouldFallback)
        Assert.Equal(FileEngineFallbackKind.None, result.FallbackKind)
    End Sub

    <Theory>
    <InlineData(12, "permission", False)>
    <InlineData(12, "access-denied", False)>
    <InlineData(11, "target-missing", True)>
    Public Sub BlockModeTurnsRefusalIntoFallback(exitCode As Integer, reason As String, sourceSeen As Boolean)
        AssertFallback(Classify(exitCode, Envelope(exitCode, reason), Options(sourceSeen, blockMode:=True)))
    End Sub

    <Theory>
    <InlineData(12, "permission", True)>
    <InlineData(12, "access-denied", True)>
    <InlineData(11, "target-missing", True)>
    Public Sub WithoutBlockModeTheOutcomeStaysOperational(exitCode As Integer, reason As String, sourceSeen As Boolean)
        AssertNoFallback(Classify(exitCode, Envelope(exitCode, reason), Options(sourceSeen, blockMode:=False)))
    End Sub

    <Theory>
    <InlineData(11, "target-missing")>
    <InlineData(12, "protected-target")>
    <InlineData(2, "file-in-use")>
    <InlineData(13, "volume-full")>
    Public Sub OtherOutcomesStayOperationalInBlockMode(exitCode As Integer, reason As String)
        AssertNoFallback(Classify(exitCode, Envelope(exitCode, reason), Options(sourceSeen:=False, blockMode:=True)))
    End Sub

    <Fact>
    Public Sub PermissionIsAnAccessDeniedOutcome()
        Dim result = Classify(12, Envelope(12, "permission"), Options(sourceSeen:=True, blockMode:=False))
        Assert.Equal(FileEngineOutcomeKind.AccessDenied, result.OutcomeKind)
        Assert.True(FileEngineFallbackPolicy.IsNeverFallbackOperationalOutcome(12, "permission"))
    End Sub

    <Theory>
    <InlineData(",""numbers"":{""copiedFiles"":1}")>
    <InlineData(",""undo"":{""available"":true}")>
    Public Sub CompletedItemKeepsTheOutcome(extra As String)
        AssertNoFallback(Classify(12, Envelope(12, "permission", extra:=extra), Options(True, True)))
    End Sub

    <Fact>
    Public Sub FailedAndSkippedCountersAreNotCompletedItems()
        Dim json = Envelope(12, "permission", extra:=",""numbers"":{""copiedFiles"":0,""failedFiles"":1,""alreadyThereFiles"":2}")
        AssertFallback(Classify(12, json, Options(True, True)))
    End Sub

    <Fact>
    Public Sub FailedVerdictKeepsTheOutcome()
        AssertNoFallback(Classify(12, Envelope(12, "permission", verdict:="Failed", status:="failed"), Options(True, True)))
    End Sub

    <Fact>
    Public Sub StoppedRunKeepsTheOutcome()
        AssertNoFallback(Classify(16, Envelope(16, "permission", status:="stopped"), Options(True, True)))
    End Sub

    <Fact>
    Public Sub TierARunnerAppliesTheCheck()
        Dim transport As New CannedTransport With {.ExitCode = 12, .Json = Envelope(12, "permission")}
        Dim runner As New FileEngineTierARunner(transport:=transport)

        AssertFallback(runner.RunWithResolvedEngine("C:\engine\filedo.exe", Nothing, Options(True, True)))
    End Sub

    Private NotInheritable Class CannedTransport
        Implements IFileEngineProcessTransport

        Public Property ExitCode As Integer
        Public Property Json As String

        Public Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput Implements IFileEngineProcessTransport.Execute
            Return New FileEngineProcessOutput With {.Started = True, .ExitCode = ExitCode, .StandardOutput = Json}
        End Function
    End Class

End Class
