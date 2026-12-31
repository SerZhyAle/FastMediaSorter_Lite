Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' WINDOWS-FILE-ENGINE v0.1 conformance case E4 (state isolation &amp; nohist vs vd),
''' net48 Win32 command-line quoting, and Job Object wrapper verification.
''' </summary>
Public NotInheritable Class FileEngineIsolationTests

    Private Shared Function ParseSampleManifest() As FileEngineManifest
        Dim manifest As FileEngineManifest = Nothing
        Dim err As String = ""
        Assert.True(FileEngineManifest.TryParse(
            FileEngineManifestTests.SampleManifestJson,
            "C:\Tools\filedo.exe",
            New DateTime(2026, 12, 26, 5, 0, 0, DateTimeKind.Utc),
            manifest,
            err))
        Return manifest
    End Function

    <Theory>
    <InlineData("copy", True)>
    <InlineData("list", False)>
    <InlineData("secure", True)>
    <InlineData("query system", False)>
    Public Sub NonVdOperationsSetIsolatedStateDirAndHonorManifestNoHist(operationName As String, expectsNoHist As Boolean)
        Dim manifest As FileEngineManifest = ParseSampleManifest()
        Dim opts As New FileEngineIsolationOptions With {
            .ProductName = "TestProduct",
            .StateDirectory = "C:\State\TestProduct\filedo-state",
            .SuppressHistory = True
        }

        Dim plan As FileEngineLaunchPlan = FileEngineIsolation.BuildLaunchPlan(
            operationName,
            New String() {operationName, "C:\Src\a.txt"},
            manifest,
            opts,
            eventsPath:="C:\Temp\run.events.jsonl",
            stopFilePath:="C:\Temp\run.stop")

        Assert.False(plan.IsVirtualDiskOperation)
        Assert.False(plan.OmittedStateRedirectForVd)
        Assert.Equal("C:\State\TestProduct\filedo-state", plan.IsolatedStateDirectory)
        Assert.Equal("C:\State\TestProduct\filedo-state", plan.EnvironmentVariables(FileEngineIsolation.StateDirEnvVar))
        Assert.Equal("1", plan.EnvironmentVariables(FileEngineIsolation.AutoConfirmEnvVar))
        Assert.Equal("1", plan.EnvironmentVariables(FileEngineIsolation.NoUiEnvVar))
        Assert.Equal("0", plan.EnvironmentVariables(FileEngineIsolation.NoRecycleEnvVar))
        Assert.Equal(expectsNoHist, plan.IncludesNoHist)
        Assert.Contains("--json", plan.Arguments)
        Assert.Contains("--events", plan.Arguments)
        Assert.Contains("--stop-file", plan.Arguments)
        If expectsNoHist Then
            Assert.Contains("nohist", plan.Arguments)
        Else
            Assert.DoesNotContain("nohist", plan.Arguments)
        End If
    End Sub

    <Theory>
    <InlineData("vd new")>
    <InlineData("vd status")>
    <InlineData("create")>
    Public Sub VdOperationsOmitPrivateStateRedirectByDefault(operationName As String)
        Dim manifest As FileEngineManifest = ParseSampleManifest()
        Dim extra As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {FileEngineIsolation.StateDirEnvVar, "C:\ShouldBeOmitted\state"}
        }
        Dim opts As New FileEngineIsolationOptions With {
            .ProductName = "TestProduct",
            .StateDirectory = "C:\State\TestProduct\filedo-state",
            .UseIsolatedStateForVd = False,
            .SuppressHistory = True
        }

        Dim plan As FileEngineLaunchPlan = FileEngineIsolation.BuildLaunchPlan(
            operationName,
            New String() {operationName},
            manifest,
            opts,
            extraEnvironment:=extra)

        Assert.True(plan.IsVirtualDiskOperation)
        Assert.True(plan.OmittedStateRedirectForVd)
        Assert.Equal("", plan.IsolatedStateDirectory)
        Assert.False(plan.EnvironmentVariables.ContainsKey(FileEngineIsolation.StateDirEnvVar))
        Assert.False(plan.IncludesNoHist)
        Assert.DoesNotContain("nohist", plan.Arguments)
        Assert.Equal("1", plan.EnvironmentVariables(FileEngineIsolation.AutoConfirmEnvVar))
        Assert.Equal("1", plan.EnvironmentVariables(FileEngineIsolation.NoUiEnvVar))
    End Sub

    <Fact>
    Public Sub UseSharedStateOmitsPrivateStateRedirectWhileKeepingManifestNoHist()
        Dim manifest As FileEngineManifest = ParseSampleManifest()
        Dim extra As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {FileEngineIsolation.StateDirEnvVar, "C:\ShouldBeOmitted\state"}
        }
        Dim opts As New FileEngineIsolationOptions With {
            .ProductName = "TestProduct",
            .StateDirectory = "C:\State\TestProduct\filedo-state",
            .UseSharedState = True,
            .SuppressHistory = True
        }

        Dim plan As FileEngineLaunchPlan = FileEngineIsolation.BuildLaunchPlan(
            "copy",
            New String() {"copy", "C:\Src\a.txt"},
            manifest,
            opts,
            extraEnvironment:=extra)

        Assert.False(plan.IsVirtualDiskOperation)
        Assert.False(plan.OmittedStateRedirectForVd)
        Assert.Equal("", plan.IsolatedStateDirectory)
        Assert.False(plan.EnvironmentVariables.ContainsKey(FileEngineIsolation.StateDirEnvVar))
        Assert.Equal("1", plan.EnvironmentVariables(FileEngineIsolation.AutoConfirmEnvVar))
        Assert.Equal("1", plan.EnvironmentVariables(FileEngineIsolation.NoUiEnvVar))
        Assert.True(plan.IncludesNoHist)
        Assert.Contains("nohist", plan.Arguments)
    End Sub

    <Fact>
    Public Sub DefaultStateDirectoryUsesLocalAppDataAndSanitizesProductName()
        Dim resolved As String = FileEngineIsolation.ResolveDefaultStateDirectory("Fast:Media/Sorter", "C:\Users\u\AppData\Local")
        Assert.Equal(Path.Combine("C:\Users\u\AppData\Local", "Fast-Media-Sorter", "filedo-state"), resolved)
    End Sub

    <Theory>
    <InlineData("", """""")>
    <InlineData("copy", "copy")>
    <InlineData("--json", "--json")>
    <InlineData("C:\Work\file.txt", "C:\Work\file.txt")>
    <InlineData("C:\Program Files\My App\file.txt", """C:\Program Files\My App\file.txt""")>
    <InlineData("C:\Folder With Spaces\", """C:\Folder With Spaces\\""")>
    <InlineData("say ""hi""", """say \""hi\""""")>
    <InlineData("a\""b", """a\\\""b""")>
    <InlineData("\\server\share name\file.txt", """\\server\share name\file.txt""")>
    <InlineData("tab" & vbTab & "value", """tab" & vbTab & "value""")>
    Public Sub QuoteArgumentMatchesWin32CommandLineToArgvWRules(raw As String, expected As String)
        Assert.Equal(expected, FileEngineCommandLine.QuoteArgument(raw))
    End Sub

    <Fact>
    Public Sub JoinArgumentsHandlesNullEmptyAndMixedArguments()
        Dim joined As String = FileEngineCommandLine.JoinArguments(New String() {"copy", "C:\My Dir\", "", "say ""ok""", "--json"})
        Assert.Equal("copy ""C:\My Dir\\"" """" ""say \""ok\"""" --json", joined)
    End Sub

    <Fact>
    Public Sub JobObjectStructSizeMatchesWin32AbiAndCreatesKillOnCloseJob()
        Dim expectedSize As Integer = If(IntPtr.Size = 8, 144, 112)
        Assert.Equal(expectedSize, FileEngineJobObject.ExtendedLimitInfoStructSize)

        Dim job As FileEngineJobObject = Nothing
        Dim win32Err As Integer = 0
        Assert.True(FileEngineJobObject.TryCreateKillOnClose(job, win32Err))
        Assert.NotNull(job)
        Assert.True(job.IsValid)
        Assert.Equal(0, win32Err)

        ' Idempotent dispose.
        job.Dispose()
        Assert.False(job.IsValid)
        job.Dispose()
    End Sub

End Class
