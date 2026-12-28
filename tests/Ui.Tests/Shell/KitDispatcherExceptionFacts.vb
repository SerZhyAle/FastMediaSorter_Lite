Option Strict On

Imports System.IO
Imports System.Windows
Imports System.Windows.Threading
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class KitDispatcherExceptionFacts

    Private Shared Function ReadLogFile(path As String) As String
        If Not File.Exists(path) Then Return String.Empty
        Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
            Using sr As New StreamReader(fs)
                Return sr.ReadToEnd()
            End Using
        End Using
    End Function

    Private Shared Function CountOccurrences(text As String, token As String) As Integer
        If String.IsNullOrEmpty(text) OrElse String.IsNullOrEmpty(token) Then Return 0
        Dim count As Integer = 0
        Dim idx As Integer = 0
        While True
            idx = text.IndexOf(token, idx, StringComparison.Ordinal)
            If idx < 0 Then Exit While
            count += 1
            idx += token.Length
        End While
        Return count
    End Function

    <Fact>
    Public Sub EnsureDispatcherExceptionHook_SubscribesOncePerApplicationForBothHosts()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost(dark:=False, factor:=1.0)
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim app As Application = Application.Current
                Assert.NotNull(app)

                Try
                    fmsl.KitWindows.DetachDispatcherExceptionHookForTesting()
                    FastMediaSorterCompanion.KitWindows.DetachDispatcherExceptionHookForTesting()

                    Dim viewerBefore As Integer = fmsl.KitWindows.DispatcherHookAttachCount
                    Assert.True(fmsl.KitWindows.EnsureDispatcherExceptionHook(app))
                    Assert.False(fmsl.KitWindows.EnsureDispatcherExceptionHook(app))
                    Assert.False(fmsl.KitWindows.EnsureDispatcherExceptionHook(app))
                    Assert.Equal(viewerBefore + 1, fmsl.KitWindows.DispatcherHookAttachCount)

                    Dim companionBefore As Integer = FastMediaSorterCompanion.KitWindows.DispatcherHookAttachCount
                    Assert.True(FastMediaSorterCompanion.KitWindows.EnsureDispatcherExceptionHook(app))
                    Assert.False(FastMediaSorterCompanion.KitWindows.EnsureDispatcherExceptionHook(app))
                    Assert.False(FastMediaSorterCompanion.KitWindows.EnsureDispatcherExceptionHook(app))
                    Assert.Equal(companionBefore + 1, FastMediaSorterCompanion.KitWindows.DispatcherHookAttachCount)
                Finally
                    fmsl.KitWindows.DetachDispatcherExceptionHookForTesting()
                    FastMediaSorterCompanion.KitWindows.DetachDispatcherExceptionHookForTesting()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Viewer_DispatcherUnhandledException_LogsRedactedOnceAndNotifiesUiFaultReporter()
        Sta.Run(
            Sub()
                Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms-wpf-viewer-log-" & Guid.NewGuid().ToString("N"))
                Directory.CreateDirectory(tempDir)
                Dim prevReporter As Action(Of Exception) = fmsl.AppFileLogger.UiFaultReporter
                Dim reportedCount As Integer = 0
                Dim reportedEx As Exception = Nothing

                Try
                    fmsl.AppFileLogger.ResetForTesting()
                    fmsl.AppFileLogger.LogDirectoryOverride = tempDir
                    fmsl.AppFileLogger.Initialize()
                    fmsl.AppFileLogger.UiFaultReporter =
                        Sub(ex)
                            reportedCount += 1
                            reportedEx = ex
                        End Sub

                    Dim host As New ShellFixtureHost(dark:=False, factor:=1.0)
                    KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                    Dim app As Application = Application.Current
                    Assert.NotNull(app)

                    fmsl.KitWindows.DetachDispatcherExceptionHookForTesting()
                    FastMediaSorterCompanion.KitWindows.DetachDispatcherExceptionHookForTesting()

                    Assert.True(fmsl.KitWindows.EnsureDispatcherExceptionHook(app))
                    Assert.False(fmsl.KitWindows.EnsureDispatcherExceptionHook(app))

                    app.Dispatcher.BeginInvoke(DispatcherPriority.Normal, New Action(
                        Sub()
                            Throw New InvalidOperationException("wpf viewer boom token=viewer-secret-77")
                        End Sub))
                    Sta.PumpDispatcher()

                    Dim text As String = ReadLogFile(fmsl.AppFileLogger.LogFilePath)
                    Assert.Equal(1, CountOccurrences(text, "WPF dispatcher exception"))
                    Assert.Contains("wpf viewer boom", text)
                    Assert.Contains("[REDACTED]", text)
                    Assert.DoesNotContain("viewer-secret-77", text)
                    Assert.Equal(1, reportedCount)
                    Assert.NotNull(reportedEx)
                Finally
                    fmsl.KitWindows.DetachDispatcherExceptionHookForTesting()
                    fmsl.AppFileLogger.UiFaultReporter = prevReporter
                    fmsl.AppFileLogger.ResetForTesting()
                    fmsl.AppFileLogger.LogDirectoryOverride = Nothing
                    Try : Directory.Delete(tempDir, True) : Catch : End Try
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Companion_DispatcherUnhandledException_LogsRedactedOnceToCompanionLog()
        Sta.Run(
            Sub()
                Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms-wpf-companion-log-" & Guid.NewGuid().ToString("N"))
                Directory.CreateDirectory(tempDir)

                Try
                    FastMediaSorterCompanion.AppFileLogger.LogDirectoryOverride = tempDir
                    FastMediaSorterCompanion.AppFileLogger.ResetForTesting()

                    Dim host As New ShellFixtureHost(dark:=False, factor:=1.0)
                    KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                    Dim app As Application = Application.Current
                    Assert.NotNull(app)

                    fmsl.KitWindows.DetachDispatcherExceptionHookForTesting()
                    FastMediaSorterCompanion.KitWindows.DetachDispatcherExceptionHookForTesting()

                    Assert.True(FastMediaSorterCompanion.KitWindows.EnsureDispatcherExceptionHook(app))
                    Assert.False(FastMediaSorterCompanion.KitWindows.EnsureDispatcherExceptionHook(app))

                    app.Dispatcher.BeginInvoke(DispatcherPriority.Normal, New Action(
                        Sub()
                            Throw New InvalidOperationException("wpf companion boom password=companion-secret-88")
                        End Sub))
                    Sta.PumpDispatcher()

                    Dim text As String = ReadLogFile(FastMediaSorterCompanion.AppFileLogger.LogFilePath)
                    Assert.Equal(1, CountOccurrences(text, "WPF dispatcher exception"))
                    Assert.Contains("wpf companion boom", text)
                    Assert.Contains("[REDACTED]", text)
                    Assert.DoesNotContain("companion-secret-88", text)
                Finally
                    FastMediaSorterCompanion.KitWindows.DetachDispatcherExceptionHookForTesting()
                    FastMediaSorterCompanion.AppFileLogger.ResetForTesting()
                    FastMediaSorterCompanion.AppFileLogger.LogDirectoryOverride = Nothing
                    Try : Directory.Delete(tempDir, True) : Catch : End Try
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Viewer_FatalDispatcherException_LogsRedactedAndDoesNotSwallowOrNotifyUi()
        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms-wpf-viewer-fatal-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tempDir)
        Dim prevReporter As Action(Of Exception) = fmsl.AppFileLogger.UiFaultReporter
        Dim reportedCount As Integer = 0

        Try
            fmsl.AppFileLogger.ResetForTesting()
            fmsl.AppFileLogger.LogDirectoryOverride = tempDir
            fmsl.AppFileLogger.Initialize()
            fmsl.AppFileLogger.UiFaultReporter = Sub(ex) reportedCount += 1

            Dim handled As Boolean = fmsl.KitWindows.HandleDispatcherException(
                New OutOfMemoryException("fatal viewer fault token=fatal-secret-55"))

            Assert.False(handled)
            Assert.Equal(0, reportedCount)
            Dim text As String = ReadLogFile(fmsl.AppFileLogger.LogFilePath)
            Assert.Contains("Fatal WPF dispatcher exception", text)
            Assert.Contains("fatal viewer fault", text)
            Assert.Contains("[REDACTED]", text)
            Assert.DoesNotContain("fatal-secret-55", text)
        Finally
            fmsl.AppFileLogger.UiFaultReporter = prevReporter
            fmsl.AppFileLogger.ResetForTesting()
            fmsl.AppFileLogger.LogDirectoryOverride = Nothing
            Try : Directory.Delete(tempDir, True) : Catch : End Try
        End Try
    End Sub

End Class
