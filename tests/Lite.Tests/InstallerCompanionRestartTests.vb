#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports Xunit

''' <summary>
''' Source-contract tests for FMSWIN-1535: silent and cross-session updates record the user
''' sessions running Share Manager before stopping it, restart Share Manager (--tray) in each
''' recorded session afterward, log the outcome to the Setup log, and leave uninstall unchanged.
''' </summary>
Public Class InstallerCompanionRestartTests

    <Fact>
    Public Sub StopScriptRecordsRunningSessionsAndRestartsViaInteractiveTask()
        Dim text As String = ReadInstallerFile("stop-companion.ps1")

        Assert.Contains("[string]$Action = 'stop'", text)
        Assert.Contains("[string]$RecordPath = ''", text)
        Assert.Contains("[string]$LogPath = ''", text)
        Assert.Contains("[switch]$SkipCurrentSession", text)
        Assert.Contains("Win32_Process", text)
        Assert.Contains("GetOwnerSid", text)
        Assert.Contains("GetOwner", text)
        Assert.Contains("Schedule.Service", text)
        Assert.Contains("LogonType = 3", text)
        Assert.Contains("RunLevel = 0", text)
        Assert.Contains("ExecutionTimeLimit = 'PT0S'", text)
        Assert.Contains("'--tray'", text)
        Assert.Contains("DeleteTask", text)
        Assert.Contains("SessionId", text)
    End Sub

    <Theory>
    <InlineData("FastMediaSorter.iss", "StopCompanionWorkerWithRecord")>
    <InlineData("FastMediaSorterServer.iss", "StopEverythingWithRecord")>
    Public Sub BothInstallersRecordAndRestartStoppedShareManagerSessions(scriptName As String, stopProcName As String)
        Dim iss As String = ReadInstallerFile(scriptName)

        Dim prepareStart As Integer = iss.IndexOf("function PrepareToInstall(", StringComparison.Ordinal)
        Assert.True(prepareStart > 0, scriptName & " missing PrepareToInstall")
        Dim prepareEnd As Integer = iss.IndexOf("end;", prepareStart, StringComparison.Ordinal)
        Assert.True(prepareEnd > prepareStart)
        Dim prepareBody As String = iss.Substring(prepareStart, prepareEnd - prepareStart)
        Assert.Contains(stopProcName, prepareBody)
        Assert.Contains("CompanionSessionsRecordPath", prepareBody)
        Assert.Contains("CompanionStopLogPath", prepareBody)
        Assert.Contains("LogLinesFromFile", prepareBody)

        Dim relaunchStart As Integer = iss.IndexOf("procedure RelaunchShareManagerToTray;", StringComparison.Ordinal)
        Assert.True(relaunchStart > 0, scriptName & " missing RelaunchShareManagerToTray")
        Dim relaunchEnd As Integer = iss.IndexOf("function PrepareToInstall(", relaunchStart, StringComparison.Ordinal)
        Assert.True(relaunchEnd > relaunchStart)
        Dim relaunchBody As String = iss.Substring(relaunchStart, relaunchEnd - relaunchStart)
        Assert.Contains("-Action restart", relaunchBody)
        Assert.Contains("-RecordPath", relaunchBody)
        Assert.Contains("-LogPath", relaunchBody)
        Assert.Contains("LogLinesFromFile", relaunchBody)
        Assert.Contains("was not running before Setup", relaunchBody)

        Assert.Contains("if CurStep = ssDone then", iss)
        Assert.Contains("RelaunchShareManagerToTray;", iss)
    End Sub

    <Theory>
    <InlineData("FastMediaSorter.iss", "StopCompanionWorker(")>
    <InlineData("FastMediaSorterServer.iss", "StopEverything(")>
    Public Sub UninstallNeverRecordsOrRestartsShareManager(scriptName As String, expectedCall As String)
        Dim iss As String = ReadInstallerFile(scriptName)

        Dim start As Integer = iss.IndexOf("procedure CurUninstallStepChanged(", StringComparison.Ordinal)
        Assert.True(start > 0, scriptName & " missing CurUninstallStepChanged")
        Dim body As String = iss.Substring(start)
        Assert.Contains(expectedCall, body)
        Assert.DoesNotContain("-RecordPath", body)
        Assert.DoesNotContain("RelaunchShareManagerToTray", body)
    End Sub

    <Fact>
    Public Sub StopScriptSupportsLockDiagnosticsAndGentleIdleViewerClose()
        Dim text As String = ReadInstallerFile("stop-companion.ps1")

        Assert.Contains("'close-viewer'", text)
        Assert.Contains("'close-viewer-in-session'", text)
        Assert.Contains("'diagnose-locks'", text)
        Assert.Contains("Find-AppLockHolders", text)
        Assert.Contains("Invoke-CloseIdleViewer", text)
        Assert.Contains("serviceWasRunning", text)
        Assert.Contains("rstrtmgr.dll", text)
        Assert.Contains("WM_CLOSE = 0x0010", text)

        Dim closeStart As Integer = text.IndexOf("function Close-IdleViewerInProcess", StringComparison.Ordinal)
        Assert.True(closeStart > 0)
        Dim closeEnd As Integer = text.IndexOf("function Invoke-CompanionRestart", closeStart, StringComparison.Ordinal)
        Assert.True(closeEnd > closeStart)
        Dim closeBody As String = text.Substring(closeStart, closeEnd - closeStart)
        Assert.DoesNotContain(".Kill()", closeBody)
        Assert.DoesNotContain("Stop-Process", closeBody)
    End Sub

    <Theory>
    <InlineData("FastMediaSorter.iss")>
    <InlineData("FastMediaSorterServer.iss")>
    Public Sub BothInstallersRestoreOnAbortAndUseRestartReplace(scriptName As String)
        Dim iss As String = ReadInstallerFile(scriptName)

        Assert.Contains("RestartApplications=no", iss)
        Assert.Contains("restartreplace", iss)
        Assert.Contains("procedure DeinitializeSetup;", iss)
        Assert.Contains("LogLockedFileHolders;", iss)
        Assert.Contains("RestartShareServiceIfAutomatic;", iss)
        Assert.Contains("if not CloseIdleViewerIfSilent then", iss)
    End Sub

    <Fact>
    Public Sub UserInstallerDropsViewerAppMutexAndRestartsWallpaperHost()
        Dim iss As String = ReadInstallerFile("FastMediaSorter.iss")

        Assert.DoesNotMatch("(?mi)^AppMutex=FastMediaSorterSingleInstanceMutex", iss)
        Assert.Contains("RelaunchWallpaperHost;", iss)
    End Sub

    Private Shared Function ReadInstallerFile(fileName As String) As String
        Dim dir As String = AppContext.BaseDirectory
        While Not String.IsNullOrEmpty(dir)
            Dim candidate As String = Path.Combine(dir, "publishing", "installer", fileName)
            If File.Exists(candidate) Then Return File.ReadAllText(candidate)
            dir = Path.GetDirectoryName(dir)
        End While
        Throw New FileNotFoundException("Could not locate publishing/installer/" & fileName)
    End Function

End Class
#End If
