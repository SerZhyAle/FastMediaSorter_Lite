Option Strict On

Imports System.IO
Imports FastMediaSorterCompanion
Imports Xunit

<Collection("CompanionCrashHooks")>
Public NotInheritable Class CompanionCrashHooksTests

    Private NotInheritable Class LogSandbox
        Implements IDisposable

        Friend ReadOnly DirectoryPath As String

        Friend Sub New()
            DirectoryPath = Path.Combine(Path.GetTempPath(), "fms-companion-crash-" & Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(DirectoryPath)
            AppFileLogger.LogDirectoryOverride = DirectoryPath
            AppFileLogger.ResetForTesting()
        End Sub

        Friend Function ReadLog() As String
            Dim logPath As String = AppFileLogger.LogFilePath
            If String.IsNullOrEmpty(logPath) OrElse Not File.Exists(logPath) Then Return String.Empty
            Using fs As New FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Using sr As New StreamReader(fs)
                    Return sr.ReadToEnd()
                End Using
            End Using
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            AppFileLogger.ResetForTesting()
            AppFileLogger.LogDirectoryOverride = Nothing
            Try : Directory.Delete(DirectoryPath, True) : Catch : End Try
        End Sub
    End Class

    <Fact>
    Public Sub EnsureEarlyCrashHooksAttached_SubscribesOnceAndDoesNotDoubleSubscribe()
        Dim wasAttached As Boolean = Program.EarlyCrashHooksAttached
        Try
            Program.DetachEarlyCrashHooksForTesting()
            Assert.False(Program.EarlyCrashHooksAttached)

            Dim beforeCount As Integer = Program.EarlyCrashHooksAttachCount
            Assert.True(Program.EnsureEarlyCrashHooksAttached())
            Assert.True(Program.EarlyCrashHooksAttached)
            Assert.Equal(beforeCount + 1, Program.EarlyCrashHooksAttachCount)

            Assert.False(Program.EnsureEarlyCrashHooksAttached())
            Assert.False(Program.EnsureEarlyCrashHooksAttached())
            Assert.Equal(beforeCount + 1, Program.EarlyCrashHooksAttachCount)
        Finally
            Program.DetachEarlyCrashHooksForTesting()
            If wasAttached Then Program.EnsureEarlyCrashHooksAttached()
        End Try
    End Sub

    <Fact>
    Public Sub HandleUnhandledException_LogsRedactedExceptionBeforeExplicitLoggerInitialize()
        Using box As New LogSandbox()
            Program.HandleUnhandledException(New InvalidOperationException("early crash token=top-secret-42"), True)

            Dim text As String = box.ReadLog()
            Assert.Contains("Unhandled exception (terminating=True)", text)
            Assert.Contains("early crash", text)
            Assert.Contains("[REDACTED]", text)
            Assert.DoesNotContain("top-secret-42", text)
        End Using
    End Sub

    <Fact>
    Public Sub HandleUnhandledException_LogsRedactedNonExceptionObject()
        Using box As New LogSandbox()
            Program.HandleUnhandledException("raw-object password=hidden-early-pass", True)

            Dim text As String = box.ReadLog()
            Assert.Contains("Unhandled non-exception object (terminating=True)", text)
            Assert.Contains("[REDACTED]", text)
            Assert.DoesNotContain("hidden-early-pass", text)
        End Using
    End Sub

    <Fact>
    Public Sub HandleUnobservedTaskException_LogsRedactedAggregateAndMarksObserved()
        Using box As New LogSandbox()
            Dim observed As Boolean = False
            Dim agg As New AggregateException(New InvalidOperationException("task fault secret=bg-secret-99"))

            Program.HandleUnobservedTaskException(agg, Sub() observed = True)

            Assert.True(observed)
            Dim text As String = box.ReadLog()
            Assert.Contains("Unobserved task exception", text)
            Assert.Contains("task fault", text)
            Assert.Contains("[REDACTED]", text)
            Assert.DoesNotContain("bg-secret-99", text)
        End Using
    End Sub

    <Fact>
    Public Sub KitWindows_HandleDispatcherException_LogsRedactedNonFatalAndKeepsRecoverable()
        Using box As New LogSandbox()
            Dim handled As Boolean = KitWindows.HandleDispatcherException(
                New InvalidOperationException("wpf companion fault token=wpf-comp-secret"))

            Assert.True(handled)
            Dim text As String = box.ReadLog()
            Assert.Contains("WPF dispatcher exception", text)
            Assert.Contains("wpf companion fault", text)
            Assert.Contains("[REDACTED]", text)
            Assert.DoesNotContain("wpf-comp-secret", text)
        End Using
    End Sub

    <Fact>
    Public Sub KitWindows_HandleDispatcherException_LogsFatalAndWrappedFatalWithoutSwallowing()
        Using box As New LogSandbox()
            Dim directHandled As Boolean = KitWindows.HandleDispatcherException(
                New OutOfMemoryException("oom password=oom-secret-1"))
            Dim wrappedHandled As Boolean = KitWindows.HandleDispatcherException(
                New InvalidOperationException("outer", New AccessViolationException("inner token=av-secret-2")))

            Assert.False(directHandled)
            Assert.False(wrappedHandled)
            Dim text As String = box.ReadLog()
            Assert.Contains("Fatal WPF dispatcher exception", text)
            Assert.DoesNotContain("oom-secret-1", text)
            Assert.DoesNotContain("av-secret-2", text)
        End Using
    End Sub

    <Fact>
    Public Sub KitWindows_HandleDispatcherException_DoesNotSwallowReentrantFault()
        Using box As New LogSandbox()
            Dim innerHandled As Boolean = True
            Dim outerHandled As Boolean = KitWindows.HandleDispatcherException(
                New InvalidOperationException("outer fault"),
                reportFault:=Sub(ex)
                                 innerHandled = KitWindows.HandleDispatcherException(New InvalidOperationException("nested fault"))
                             End Sub)

            Assert.True(outerHandled)
            Assert.False(innerHandled)
            Dim text As String = box.ReadLog()
            Assert.Contains("WPF dispatcher exception", text)
            Assert.Contains("Re-entrant WPF dispatcher exception", text)
        End Using
    End Sub

    <Fact>
    Public Sub Initialize_UsesCompanionSessionLog_ImportsLegacyWarning_AndLeavesLegacyFilesUntouched()
        Using box As New LogSandbox()
            Dim legacyLog As String = Path.Combine(box.DirectoryPath, "companion.log")
            Dim legacyOld As String = Path.Combine(box.DirectoryPath, "companion.log.old")
            Dim legacyContent As String = "Session started: 2026-10-01 10:00:00.0000; PID=2147483647; version=26.10.1.1000" & vbLf
            File.WriteAllText(legacyLog, legacyContent)
            File.WriteAllText(legacyOld, "old generation")

            AppFileLogger.Initialize()
            AppFileLogger.LogStamped("rotation probe oldPin=123456 newPin=654321 token=abc-secret")

            Dim activePath As String = AppFileLogger.LogFilePath
            Assert.True(AppFileLogger.IsReady)
            Assert.False(AppFileLogger.SessionLogUnavailable)
            Assert.StartsWith("companion-", Path.GetFileName(activePath), StringComparison.Ordinal)
            Assert.EndsWith(".log", activePath, StringComparison.Ordinal)
            Assert.Equal(Path.Combine(box.DirectoryPath, Sza.DiagnosticsKit.CrashLog.FileName), AppFileLogger.CrashLogFilePath)
            Assert.False(File.Exists(AppFileLogger.CrashLogFilePath))

            Dim text As String = box.ReadLog()
            Assert.Contains("Previous session PID=2147483647", text)
            Assert.Contains("; version=" & AppFileLogger.VersionText(), text)
            Assert.DoesNotContain("123456", text)
            Assert.DoesNotContain("654321", text)
            Assert.DoesNotContain("abc-secret", text)
            Assert.Equal(legacyContent, File.ReadAllText(legacyLog))
            Assert.Equal("old generation", File.ReadAllText(legacyOld))
        End Using
    End Sub

    <Fact>
    Public Sub UnwritableDirectoryOverride_SetsSessionLogUnavailableWithoutThrowing()
        Dim blockerFile As String = Path.Combine(Path.GetTempPath(), "fms-companion-log-blocker-" & Guid.NewGuid().ToString("N"))
        File.WriteAllText(blockerFile, "not a directory")
        Try
            AppFileLogger.LogDirectoryOverride = blockerFile
            AppFileLogger.ResetForTesting()

            AppFileLogger.Initialize()
            AppFileLogger.WriteLine("must not throw")

            Assert.False(AppFileLogger.IsReady)
            Assert.True(AppFileLogger.SessionLogUnavailable)
            Assert.Equal("", AppFileLogger.LogFilePath)
        Finally
            AppFileLogger.ResetForTesting()
            AppFileLogger.LogDirectoryOverride = Nothing
            Try : File.Delete(blockerFile) : Catch : End Try
        End Try
    End Sub

    <Fact>
    Public Sub RecordCrash_WritesRedactedContainedRecordAndProgramHasNoDuplicateCrashHandlers()
        Using box As New LogSandbox()
            AppFileLogger.Initialize()
            Assert.True(AppFileLogger.RecordCrash(Sza.DiagnosticsKit.CrashKind.Contained, New InvalidOperationException("ui crash token=crash-secret-77")))
            Assert.True(File.Exists(AppFileLogger.CrashLogFilePath))
            Dim crashText As String = File.ReadAllText(AppFileLogger.CrashLogFilePath)
            Assert.Contains("contained", crashText)
            Assert.Contains("[REDACTED]", crashText)
            Assert.DoesNotContain("crash-secret-77", crashText)

            Dim programCode As String = ExchangeTestSupport.CodeOnly(File.ReadAllText(Path.Combine(ExchangeTestSupport.RepoRoot(), "src", "FastMediaSorterCompanion", "Program.vb")))
            Assert.DoesNotContain("AddHandler AppDomain.CurrentDomain.UnhandledException", programCode)
            Assert.DoesNotContain("AddHandler Threading.Tasks.TaskScheduler.UnobservedTaskException", programCode)
            Assert.DoesNotContain("Private Sub OnUnhandledException", programCode)
            Assert.DoesNotContain("Private Sub OnUnobservedTaskException", programCode)
        End Using
    End Sub

End Class
