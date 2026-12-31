Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports Xunit

''' <summary>Tests that drive the process-wide logger run alone. The redactor drops a line it cannot clean within half a
''' second (a time-out marker takes its place), and on a machine loaded by parallel tests that hit a line the test
''' reads back (FMSWIN-1197).</summary>
<CollectionDefinition("AppFileLogger", DisableParallelization:=True)>
Public NotInheritable Class AppFileLoggerCollection
End Class

''' <summary>
''' 105 L07 (057.S13-10, S13-12): the log rotation never deletes a generation it does not own and
''' keeps stranded data, and initialization is transactional - a failure at any step gives back
''' exactly what that attempt acquired, a retry subscribes once and holds one handle.
''' </summary>
<Collection("AppFileLogger")>
Public Class LoggerOwnershipTests

    ' ------------------------------------------------------------------ rotation ----

    ''' <summary>An in-memory folder whose operations fail on demand.</summary>
    Private NotInheritable Class FakeFs
        Implements ILogFileOps

        Friend ReadOnly Files As New Dictionary(Of String, Long)(StringComparer.OrdinalIgnoreCase)
        Friend ReadOnly Calls As New List(Of String)()
        Friend FailOn As Func(Of String, Boolean) = Function(op) False

        Private Sub Maybe(op As String)
            Calls.Add(op)
            If FailOn(op) Then Throw New IOException("injected failure: " & op)
        End Sub

        Public Function Exists(path As String) As Boolean Implements ILogFileOps.Exists
            Return Files.ContainsKey(path)
        End Function

        Public Function Length(path As String) As Long Implements ILogFileOps.Length
            Return Files(path)
        End Function

        Public Sub Move(source As String, destination As String) Implements ILogFileOps.Move
            Maybe("move:" & IO.Path.GetFileName(source) & ">" & IO.Path.GetFileName(destination))
            If Files.ContainsKey(destination) Then Throw New IOException("destination exists")
            Files(destination) = Files(source)
            Files.Remove(source)
        End Sub

        Public Sub Replace(source As String, destination As String, backup As String) Implements ILogFileOps.Replace
            Maybe("replace")
            Files(backup) = Files(destination)
            Files(destination) = Files(source)
            Files.Remove(source)
        End Sub

        Public Sub Delete(path As String) Implements ILogFileOps.Delete
            Maybe("delete:" & IO.Path.GetFileName(path))
            Files.Remove(path)
        End Sub

        Public Function StagingFiles(folder As String, prefix As String) As IEnumerable(Of String) Implements ILogFileOps.StagingFiles
            Return Files.Keys.Where(Function(k) IO.Path.GetFileName(k).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList()
        End Function
    End Class

    Private Const Dir As String = "X:\logs"
    Private Shared ReadOnly Current As String = Dir & "\current.log"
    Private Shared ReadOnly Previous As String = Dir & "\previous.log"

    Private Shared Function Oversized() As Long
        Return AppFileLogger.Max_Log_Bytes + 1
    End Function

    <Fact>
    Public Sub An_oversized_log_rolls_to_previous_and_the_current_name_is_free()
        Dim fs As New FakeFs()
        fs.Files(Current) = Oversized()
        Assert.True(AppFileLogger.RotateIfOversized(Current, fs))
        Assert.False(fs.Files.ContainsKey(Current))
        Assert.Equal(Oversized(), fs.Files(Previous))
        Assert.DoesNotContain(fs.Files.Keys, Function(k) k.Contains(AppFileLogger.Staging_Prefix))
    End Sub

    <Fact>
    Public Sub An_existing_previous_log_is_replaced_atomically_never_deleted_first()
        Dim fs As New FakeFs()
        fs.Files(Current) = Oversized()
        fs.Files(Previous) = 123
        Assert.True(AppFileLogger.RotateIfOversized(Current, fs))
        Assert.DoesNotContain("delete:previous.log", fs.Calls)
        Assert.Contains("replace", fs.Calls)
        Assert.Equal(Oversized(), fs.Files(Previous))
    End Sub

    <Fact>
    Public Sub A_locked_previous_log_puts_the_data_back_when_the_current_name_is_free()
        Dim fs As New FakeFs()
        fs.Files(Current) = Oversized()
        fs.Files(Previous) = 123
        fs.FailOn = Function(op) op = "replace"
        Assert.False(AppFileLogger.RotateIfOversized(Current, fs))
        Assert.Equal(Oversized(), fs.Files(Current)) ' nothing lost, nothing stranded
        Assert.Equal(123L, fs.Files(Previous)) ' the old generation is untouched
        Assert.DoesNotContain(fs.Files.Keys, Function(k) k.Contains(AppFileLogger.Staging_Prefix))
    End Sub

    <Fact>
    Public Sub When_another_process_already_started_a_new_log_the_staging_data_is_retained_not_overwritten()
        Dim fs As New FakeFs()
        fs.Files(Current) = Oversized()
        fs.Files(Previous) = 123
        ' The publication fails, and by then another start has created its own current.log.
        fs.FailOn = Function(op)
                        If op = "replace" Then
                            fs.Files(Current) = 77
                            Return True
                        End If
                        Return False
                    End Function
        Assert.False(AppFileLogger.RotateIfOversized(Current, fs))
        Assert.Equal(77L, fs.Files(Current)) ' the other writer's log is not clobbered
        Dim stranded As List(Of String) = fs.Files.Keys.Where(Function(k) k.Contains(AppFileLogger.Staging_Prefix)).ToList()
        Assert.Single(stranded) ' ...and the rolled-away data is still on disk
        Assert.Equal(Oversized(), fs.Files(stranded(0)))
    End Sub

    <Fact>
    Public Sub A_stranded_rotation_is_finished_by_the_next_start_when_previous_log_is_free()
        Dim fs As New FakeFs()
        Dim stranded As String = Dir & "\" & AppFileLogger.Staging_Prefix & "abc"
        fs.Files(stranded) = 999
        fs.Files(Current) = 10 ' small: no new rotation
        Assert.False(AppFileLogger.RotateIfOversized(Current, fs))
        Assert.Equal(999L, fs.Files(Previous))
        Assert.False(fs.Files.ContainsKey(stranded))
    End Sub

    <Fact>
    Public Sub A_stranded_rotation_never_overwrites_an_existing_previous_log()
        Dim fs As New FakeFs()
        Dim stranded As String = Dir & "\" & AppFileLogger.Staging_Prefix & "abc"
        fs.Files(stranded) = 999
        fs.Files(Previous) = 5
        fs.Files(Current) = 10
        AppFileLogger.RotateIfOversized(Current, fs)
        Assert.Equal(5L, fs.Files(Previous))
        Assert.True(fs.Files.ContainsKey(stranded)) ' retained
        Assert.DoesNotContain(fs.Calls, Function(c) c.StartsWith("delete"))
    End Sub

    <Fact>
    Public Sub Two_rotators_use_different_staging_names_and_the_loser_does_nothing()
        Dim fs As New FakeFs()
        fs.Files(Current) = Oversized()
        Dim names As New List(Of String)()
        fs.FailOn = Function(op)
                        If op.StartsWith("move:current.log>") Then names.Add(op)
                        Return False
                    End Function
        Assert.True(AppFileLogger.RotateIfOversized(Current, fs))
        ' The second rotator starts after the first moved the file away: nothing to rotate.
        Assert.False(AppFileLogger.RotateIfOversized(Current, fs))
        Assert.Single(names)
        Assert.Equal(Oversized(), fs.Files(Previous))
    End Sub

    <Fact>
    Public Sub A_failing_first_move_leaves_everything_as_it_was()
        Dim fs As New FakeFs()
        fs.Files(Current) = Oversized()
        fs.Files(Previous) = 5
        fs.FailOn = Function(op) op.StartsWith("move:current.log>")
        Assert.False(AppFileLogger.RotateIfOversized(Current, fs))
        Assert.Equal(Oversized(), fs.Files(Current))
        Assert.Equal(5L, fs.Files(Previous))
    End Sub

    ' ---------------------------------------------------------- transactional init ----

    Private NotInheritable Class Sandbox
        Implements IDisposable

        Friend ReadOnly Directory As String = Path.Combine(Path.GetTempPath(), "fms-logger-" & Guid.NewGuid().ToString("N"))
        Private ReadOnly listenersBefore As List(Of TraceListener)

        Friend Sub New()
            System.IO.Directory.CreateDirectory(Directory)
            AppFileLogger.ResetForTesting()
            AppFileLogger.LogDirectoryOverride = Directory
            listenersBefore = ListenersNow()
        End Sub

        ''' <summary>The listener list belongs to the whole process, and code of a parallel test may add or remove one of its own.
        ''' So this counts what the logger put there - new plain text-writer listeners - and not the length of the list.</summary>
        Friend Sub AssertOwnListeners(expected As Integer)
            Dim now As List(Of TraceListener) = ListenersNow()
            Dim own As Integer = now.Where(Function(l) l.GetType() Is GetType(TextWriterTraceListener) AndAlso Not listenersBefore.Contains(l)).Count()
            Assert.True(own = expected, "expected " & expected.ToString() & " listener(s) of the logger, found " & own.ToString() &
                        "; before: " & Names(listenersBefore) & "; now: " & Names(now))
        End Sub

        Private Shared Function ListenersNow() As List(Of TraceListener)
            Do
                Try
                    Return Trace.Listeners.Cast(Of TraceListener)().ToList()
                Catch ex As InvalidOperationException
                    ' Changed by another thread while it was read: read it again.
                End Try
            Loop
        End Function

        Private Shared Function Names(listeners As List(Of TraceListener)) As String
            Return String.Join(", ", listeners.Select(Function(l) l.GetType().Name & "/" & l.Name))
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            AppFileLogger.InitializeFaultInjector = Nothing
            AppFileLogger.ResetForTesting()
            AppFileLogger.LogDirectoryOverride = Nothing
            Try : System.IO.Directory.Delete(Directory, True) : Catch : End Try
        End Sub
    End Class

    <Theory>
    <InlineData(1)>
    <InlineData(2)>
    <InlineData(3)>
    <InlineData(4)>
    <InlineData(5)>
    <InlineData(6)>
    <InlineData(7)>
    <InlineData(8)>
    <InlineData(9)>
    <InlineData(10)>
    Public Sub A_failure_at_any_step_gives_back_everything_that_attempt_acquired(failingStep As Integer)
        Using box As New Sandbox()
            AppFileLogger.InitializeFaultInjector = Sub(stepNumber)
                                                         If stepNumber = failingStep Then Throw New IOException("injected at " & stepNumber.ToString())
                                                     End Sub
            AppFileLogger.Initialize()

            Assert.False(AppFileLogger.IsReady)
            Assert.True(AppFileLogger.SessionLogUnavailable)
            Assert.Equal("", AppFileLogger.LogFilePath)
            Assert.False(AppFileLogger.HandlersAttached)
            Assert.False(AppFileLogger.CrashCaptureInstalled)
            box.AssertOwnListeners(0)
            ' No handle is left open on any session log: each can be opened exclusively and deleted.
            For Each logFile As String In Directory.GetFiles(box.Directory, AppFileLogger.Session_Log_Prefix & "-*.log")
                Using exclusive As New FileStream(logFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
                End Using
                File.Delete(logFile)
            Next
        End Using
    End Sub

    ''' <summary>FMSWIN-1613: .NET calls the trace listener under the process-wide trace lock, so the listener must not wait
    ''' for the logger's own lock - Initialize holds that one while it asks for the trace lock, and the two froze the start.</summary>
    <Fact>
    Public Sub A_trace_line_never_waits_for_the_lock_of_the_logger()
        Using box As New Sandbox()
            AppFileLogger.Initialize()
            Assert.True(AppFileLogger.IsReady)
            Dim gate As Object = GetType(AppFileLogger).GetField("syncRoot", Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.Static).GetValue(Nothing)
            Dim written As New Threading.ManualResetEventSlim(False)
            Dim writer As New Threading.Thread(Sub()
                                                   Trace.WriteLine("written while the logger is locked")
                                                   written.Set()
                                               End Sub) With {.IsBackground = True}
            Dim inTime As Boolean
            SyncLock gate
                writer.Start()
                inTime = written.Wait(10000)
            End SyncLock
            Assert.True(writer.Join(10000))
            Assert.True(inTime, "the trace listener waited for the logger's lock")
        End Using
    End Sub

    <Theory>
    <InlineData(1)>
    <InlineData(3)>
    <InlineData(5)>
    <InlineData(6)>
    <InlineData(7)>
    <InlineData(8)>
    <InlineData(9)>
    <InlineData(10)>
    Public Sub A_retry_after_a_failure_subscribes_once_and_holds_one_handle(failingStep As Integer)
        Using box As New Sandbox()
            Dim failuresLeft As Integer = 1
            AppFileLogger.InitializeFaultInjector = Sub(stepNumber)
                                                         If stepNumber = failingStep AndAlso failuresLeft > 0 Then
                                                             failuresLeft -= 1
                                                             Throw New IOException("injected once")
                                                         End If
                                                     End Sub
            AppFileLogger.Initialize() ' fails
            Assert.False(AppFileLogger.IsReady)
            Assert.True(AppFileLogger.SessionLogUnavailable)

            AppFileLogger.Initialize() ' retries
            Assert.True(AppFileLogger.IsReady)
            Assert.False(AppFileLogger.SessionLogUnavailable)
            Assert.True(AppFileLogger.HandlersAttached)
            Assert.True(AppFileLogger.CrashCaptureInstalled)
            Assert.Equal(Path.Combine(box.Directory, "crash.log"), AppFileLogger.CrashLogFilePath)
            ' CrashCapture is process-wide: an unobserved task exception of another test may land in this file. What must
            ' not be there is this test's own failed attempt.
            If File.Exists(AppFileLogger.CrashLogFilePath) Then
                Using crash As New FileStream(AppFileLogger.CrashLogFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                    Using sr As New StreamReader(crash)
                        Assert.DoesNotContain("injected once", sr.ReadToEnd())
                    End Using
                End Using
            End If
            box.AssertOwnListeners(1)

            AppFileLogger.Initialize() ' a third call is a no-op, not a second subscription
            box.AssertOwnListeners(1)

            AppFileLogger.WriteLine("written after the retry token=retry-secret-123")
            Dim logFile As String = AppFileLogger.LogFilePath
            Assert.False(String.IsNullOrEmpty(logFile))
            Assert.StartsWith(AppFileLogger.Session_Log_Prefix & "-", Path.GetFileName(logFile))
            Using reader As New FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Using sr As New StreamReader(reader)
                    Dim text As String = sr.ReadToEnd()
                    Assert.Contains("written after the retry", text)
                    Assert.Contains("[REDACTED]", text)
                    Assert.DoesNotContain("retry-secret-123", text)
                    Assert.Equal(1, text.Split(New String() {"Session started:"}, StringSplitOptions.None).Length - 1)
#If Not NETFRAMEWORK Then
                    Dim stateLines As String() = text.Split(New String() {vbLf}, StringSplitOptions.None).
                        Where(Function(line) line.Contains("] [INFO] State: ", StringComparison.Ordinal)).ToArray()
                    Dim state As String = Assert.Single(stateLines)
                    Assert.Contains(ProductNames.Full, state)
                    Assert.Contains("; os=", state)
                    Assert.Contains("; session=", state)
                    Assert.Contains("; hostMode=", state)
                    Assert.Contains("; components=", state)
                    Assert.Contains("; shareService=", state)
                    Assert.Contains("; exchangeService=", state)
#End If
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Unwritable_log_directory_override_exposes_session_log_unavailable()
        Dim blockerFile As String = Path.Combine(Path.GetTempPath(), "fms-log-blocker-" & Guid.NewGuid().ToString("N"))
        File.WriteAllText(blockerFile, "not a directory")
        Try
            AppFileLogger.ResetForTesting()
            AppFileLogger.LogDirectoryOverride = blockerFile
            AppFileLogger.Initialize()

            Assert.False(AppFileLogger.IsReady)
            Assert.True(AppFileLogger.SessionLogUnavailable)
            Assert.Equal("", AppFileLogger.LogFilePath)
            Assert.False(AppFileLogger.HandlersAttached)
        Finally
            AppFileLogger.ResetForTesting()
            AppFileLogger.LogDirectoryOverride = Nothing
            Try : File.Delete(blockerFile) : Catch : End Try
        End Try
    End Sub

    <Fact>
    Public Sub Session_log_redacts_secrets_and_trace_fragments_and_preserves_legacy_files()
        Using box As New Sandbox()
            Dim legacyCurrent As String = Path.Combine(box.Directory, "current.log")
            Dim legacyPrevious As String = Path.Combine(box.Directory, "previous.log")
            File.WriteAllText(legacyCurrent, "legacy current")
            File.WriteAllText(legacyPrevious, "legacy previous")

            AppFileLogger.Initialize()
            Assert.True(AppFileLogger.IsReady)
            Assert.False(AppFileLogger.SessionLogUnavailable)

            AppFileLogger.WriteLine("direct token=direct-secret-42")
#If Not NETFRAMEWORK Then
            AppFileLogger.WriteLine("pin oldPin=4321 newPin=8765")
            Trace.Write("fragment token=")
            Trace.WriteLine("frag-secret-99")
            Trace.Flush()
#Else
            Debug.Write("fragment token=")
            Debug.WriteLine("frag-secret-99")
            Debug.Flush()
#End If

            Dim logFile As String = AppFileLogger.LogFilePath
            Using reader As New FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Using sr As New StreamReader(reader)
                    Dim text As String = sr.ReadToEnd()
                    Assert.Contains("direct token=[REDACTED]", text)
                    Assert.DoesNotContain("direct-secret-42", text)
#If Not NETFRAMEWORK Then
                    Assert.Contains("oldPin=[REDACTED]", text)
                    Assert.Contains("newPin=[REDACTED]", text)
                    Assert.DoesNotContain("4321", text)
                    Assert.DoesNotContain("8765", text)
                    Assert.Contains("fragment token=[REDACTED]", text)
                    Assert.DoesNotContain("frag-secret-99", text)
#End If
                End Using
            End Using
            Assert.Equal("legacy current", File.ReadAllText(legacyCurrent))
            Assert.Equal("legacy previous", File.ReadAllText(legacyPrevious))
        End Using
    End Sub

    ' ----------------------------------------------------------- concurrency tests ----

    <Fact>
    Public Sub Concurrent_rotators_race_safely_and_preserve_all_data()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-rot-conc-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Try
            Dim logFile As String = Path.Combine(dir, "current.log")
            Dim oversizedContent As Byte() = New Byte(CInt(AppFileLogger.Max_Log_Bytes + 512)) {}
            File.WriteAllBytes(logFile, oversizedContent)

            Dim tasks As New List(Of Task(Of Boolean))()
            For i As Integer = 1 To 10
                tasks.Add(Task.Run(Function() AppFileLogger.RotateIfOversized(logFile)))
            Next
            Task.WaitAll(tasks.ToArray())

            ' HOW MANY callers report the roll-over is not a property of the rotation, and is not asserted:
            ' zero is legitimate (a racer's CompleteStrandedRotations may finish the winner's staging file
            ' into previous.log before the winner reaches Publish, which then finds nothing left to
            ' publish), and so is more than one - a rename on Windows finds its source by name and then
            ' renames by handle, so two racers that both found current.log can both succeed, the second
            ' renaming the same file object wherever the first left it. Under CPU load that was seen
            ' reporting 2 and 3 with one file in the folder and every byte in it once.
            ' What must hold whatever the interleaving is that the data exists exactly once ...
            Dim totalBytes As Long = Directory.GetFiles(dir).Sum(Function(f) New FileInfo(f).Length)
            Assert.Equal(oversizedContent.LongLength, totalBytes)

            ' ... and that one quiet call afterwards leaves it where the rotation is meant to put it,
            ' whatever the race stranded (a staging file, or a log restored over a transient failure).
            AppFileLogger.RotateIfOversized(logFile)
            Assert.Equal(New String() {"previous.log"}, Directory.GetFiles(dir).Select(Function(f) Path.GetFileName(f)).ToArray())
            Assert.Equal(oversizedContent.LongLength, New FileInfo(Path.Combine(dir, "previous.log")).Length)
        Finally
            Try : Directory.Delete(dir, True) : Catch : End Try
        End Try
    End Sub

    <Fact>
    Public Sub Concurrent_writers_append_without_overwriting_or_corrupting_lines()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-log-conc-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Try
            Dim logFile As String = Path.Combine(dir, "current.log")
            Dim lineCountPerThread As Integer = 30
            Dim threadCount As Integer = 6

            Dim tasks As New List(Of Task)()
            For t As Integer = 1 To threadCount
                Dim threadId As Integer = t
                tasks.Add(Task.Run(Sub()
                                       Using stream As Stream = AppFileLogger.OpenAppendOnly(logFile)
                                           Using writer As New StreamWriter(stream)
                                               writer.AutoFlush = True
                                               For i As Integer = 1 To lineCountPerThread
                                                   writer.WriteLine("THREAD_" & threadId.ToString() & "_LINE_" & i.ToString())
                                               Next
                                           End Using
                                       End Using
                                   End Sub))
            Next
            Task.WaitAll(tasks.ToArray())

            Dim lines As String() = File.ReadAllLines(logFile)
            Assert.Equal(threadCount * lineCountPerThread, lines.Length)
            For t As Integer = 1 To threadCount
                For i As Integer = 1 To lineCountPerThread
                    Dim expected As String = "THREAD_" & t.ToString() & "_LINE_" & i.ToString()
                    Assert.Contains(expected, lines)
                Next
            Next
        Finally
            Try : Directory.Delete(dir, True) : Catch : End Try
        End Try
    End Sub

    <Fact>
    Public Sub Stranded_staging_generations_are_preserved_when_previous_log_is_locked_and_multiple_rotations_attempted()
        Dim fs As New FakeFs()
        fs.Files(Current) = Oversized()
        fs.Files(Previous) = 50
        fs.FailOn = Function(op) op = "replace"

        ' First rotation attempt fails during publish/replace
        Assert.False(AppFileLogger.RotateIfOversized(Current, fs))
        ' Staging was put back because current name was free
        Assert.Equal(Oversized(), fs.Files(Current))

        ' Now simulate another process creating current.log before rollback move can happen
        fs.FailOn = Function(op)
                        If op = "replace" Then
                            fs.Files(Current) = 12 ' another process started writing current.log
                            Return True
                        End If
                        Return False
                    End Function

        Dim stagingCreated As String = ""
        fs.Files(Current) = Oversized()
        Assert.False(AppFileLogger.RotateIfOversized(Current, fs))

        ' The stranded staging generation must be preserved, not deleted
        Dim strandedList As List(Of String) = fs.Files.Keys.Where(Function(k) k.Contains(AppFileLogger.Staging_Prefix)).ToList()
        Assert.Single(strandedList)
        Assert.Equal(Oversized(), fs.Files(strandedList(0)))
        Assert.Equal(12L, fs.Files(Current))
        Assert.Equal(50L, fs.Files(Previous))
    End Sub

    Private NotInheritable Class FakeViewerProcess
        Implements IViewerProcess

        Friend Disposed As Boolean
        Friend ThrowOnId As Boolean
        Friend ThrowOnWindow As Boolean
        Friend PidValue As Integer
        Friend HandleValue As IntPtr

        Public ReadOnly Property Id As Integer Implements IViewerProcess.Id
            Get
                If ThrowOnId Then Throw New InvalidOperationException("The process has exited.")
                Return PidValue
            End Get
        End Property

        Public ReadOnly Property MainWindowHandle As IntPtr Implements IViewerProcess.MainWindowHandle
            Get
                If ThrowOnWindow Then Throw New InvalidOperationException("The process has exited.")
                Return HandleValue
            End Get
        End Property

        Public Sub Dispose() Implements IDisposable.Dispose
            Disposed = True
        End Sub
    End Class

    <Fact>
    Public Sub Concurrent_process_discovery_tolerates_target_disappearance_and_disposes_all()
        Dim totalTasks As Integer = 8
        Dim tasks As New List(Of Task)()

        For t As Integer = 1 To totalTasks
            Dim taskIndex As Integer = t
            tasks.Add(Task.Run(Sub()
                                   Dim p1 As New FakeViewerProcess With {.PidValue = 100 + taskIndex, .HandleValue = New IntPtr(100 + taskIndex)}
                                   Dim p2 As New FakeViewerProcess With {.ThrowOnId = True}
                                   Dim p3 As New FakeViewerProcess With {.PidValue = 200 + taskIndex, .ThrowOnWindow = True}
                                   Dim pCurrent As New FakeViewerProcess With {.PidValue = 999}
                                   Dim list As New List(Of IViewerProcess) From {p1, p2, p3, pCurrent}

                                   Dim targets As List(Of ViewerProcessTarget) = ViewerProcessDiscovery.Discover(
                                       {"FastMediaSorter_LITE", "FastMediaSorter_x86"}, 999,
                                       Function(name)
                                           If name = "FastMediaSorter_x86" AndAlso (taskIndex Mod 2 = 0) Then
                                               Throw New InvalidOperationException("process enumeration fault")
                                           End If
                                           Return list
                                       End Function,
                                       Function(pid)
                                           If pid Mod 3 = 0 Then Throw New InvalidOperationException("window scan fault")
                                           Return New List(Of IntPtr) From {New IntPtr(pid)}
                                       End Function)

                                   Assert.NotNull(targets)
                                   Assert.True(p1.Disposed)
                                   Assert.True(p2.Disposed)
                                   Assert.True(p3.Disposed)
                                   Assert.True(pCurrent.Disposed)
                               End Sub))
        Next
        Task.WaitAll(tasks.ToArray())
    End Sub

End Class
