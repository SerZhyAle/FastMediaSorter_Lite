Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.DiagnosticsKit

Friend Module AppFileLogger

    ''' <summary>
    ''' Active session logs are written per process via Sza.DiagnosticsKit.DiagnosticSessionLog
    ''' (prefix "viewer", live-writer retention protection, write-time redaction, 10 sessions kept).
    ''' Normal builds cap each session log at 16 MB; the debug-logging build (build.ps1 -DebugLogging)
    ''' keeps 64 MB so a long load-study session survives. Legacy current.log / previous.log helpers
    ''' below remain only for backward compatibility with older releases and existing unit tests.
    ''' </summary>
#If FMS_DEBUG_LOGGING Then
    Friend Const Max_Log_Bytes As Long = 64L * 1024L * 1024L
#Else
    Friend Const Max_Log_Bytes As Long = 16L * 1024L * 1024L
#End If

    Friend Const Session_Log_Prefix As String = "viewer"
    Friend Const Max_Session_Files As Integer = DiagnosticSessionLog.DefaultMaxSessionFiles

    Private ReadOnly syncRoot As New Object()
#If Not NETFRAMEWORK Then
    Private ReadOnly redactor As New DiagnosticRedactor()
#End If

    Private sessionLog As DiagnosticSessionLog = Nothing
    Private crashLog As CrashLog = Nothing
    Private crashLogDirectory As String = ""
    Private crashSubscription As IDisposable = Nothing
    Private logListener As TextWriterTraceListener = Nothing
    Private isInitialized As Boolean = False
    Private sessionLogUnavailableValue As Boolean = False
    Private logPathValue As String = ""
    Private eventsAttached As Boolean = False
    Private threadExceptionAttached As Boolean = False
    Private processExitAttached As Boolean = False

    Public ReadOnly Property IsReady As Boolean
        Get
            Return isInitialized
        End Get
    End Property

    ''' <summary>True when Initialize attempted to create or attach a session log and failed,
    ''' so LogPackage can emit session_log=unavailable.</summary>
    Friend ReadOnly Property SessionLogUnavailable As Boolean
        Get
            Return sessionLogUnavailableValue
        End Get
    End Property

    ''' <summary>True while the process-wide handlers (UI ThreadException, CrashCapture, ProcessExit)
    ''' are subscribed - exactly once, whatever happened to earlier initialization attempts.</summary>
    Friend ReadOnly Property HandlersAttached As Boolean
        Get
            Return eventsAttached
        End Get
    End Property

    Friend ReadOnly Property CrashCaptureInstalled As Boolean
        Get
            Return crashSubscription IsNot Nothing
        End Get
    End Property

    Public ReadOnly Property LogFilePath As String
        Get
            Return logPathValue
        End Get
    End Property

    Friend ReadOnly Property CrashLogFilePath As String
        Get
            Return If(crashLog IsNot Nothing, crashLog.FilePath, "")
        End Get
    End Property

    ''' <summary>Resets initialization state for testing (057.S13-12).</summary>
    Friend Sub ResetForTesting()
        SyncLock syncRoot
            If threadExceptionAttached Then
                Try : RemoveHandler Application.ThreadException, AddressOf OnThreadException : Catch : End Try
                threadExceptionAttached = False
            End If
            If crashSubscription IsNot Nothing Then
                Try : crashSubscription.Dispose() : Catch : End Try
                crashSubscription = Nothing
            End If
            crashLog = Nothing
            crashLogDirectory = ""
            If processExitAttached Then
                Try : RemoveHandler AppDomain.CurrentDomain.ProcessExit, AddressOf OnProcessExit : Catch : End Try
                processExitAttached = False
            End If
            eventsAttached = False
            If logListener IsNot Nothing Then
                Try
#If NETFRAMEWORK Then
                    Debug.Listeners.Remove(logListener)
#Else
                    Trace.Listeners.Remove(logListener)
#End If
                Catch
                End Try
                Try : logListener.Dispose() : Catch : End Try
                logListener = Nothing
            End If
            If sessionLog IsNot Nothing Then
                Try : sessionLog.Dispose() : Catch : End Try
                sessionLog = Nothing
            End If
            isInitialized = False
            sessionLogUnavailableValue = False
            logPathValue = ""
        End SyncLock
    End Sub

    Friend InitializeFaultInjector As Action(Of Integer) = Nothing

    ''' <summary>Tests only: the folder logs live in, instead of next to the exe.</summary>
    Friend LogDirectoryOverride As String = Nothing

    ''' <summary>Installs CrashCapture early (before VB Startup) without creating a session log or
    ''' touching the install directory. Safe to call repeatedly; never double-subscribes.</summary>
    Friend Sub InstallEarlyCrashCapture()
        SyncLock syncRoot
            If crashSubscription IsNot Nothing Then Return
            Try
                Dim dir As String = ResolveEarlyLogDirectory()
                If String.IsNullOrEmpty(dir) Then Return
                Dim fullDir As String = Path.GetFullPath(dir)
                Dim targetCrashLog As New CrashLog(fullDir, CreateKitRedactor(), CrashLog.DefaultMaxBytes, CrashLog.DefaultKeptBytes)
                crashSubscription = CrashCapture.Install(targetCrashLog)
                crashLog = targetCrashLog
                crashLogDirectory = fullDir
            Catch
                ' Crash capture setup must never block application startup.
            End Try
        End SyncLock
    End Sub

    Public Sub Initialize()
        SyncLock syncRoot
            If isInitialized Then Return

            Dim acquiredSessionLog As DiagnosticSessionLog = Nothing
            Dim acquiredCrashLog As CrashLog = Nothing
            Dim acquiredCrashSubscription As IDisposable = Nothing
            Dim reusedCrashCapture As Boolean = False
            Dim acquiredListener As TextWriterTraceListener = Nothing
            Dim listenerAdded As Boolean = False
            Dim addedThreadException As Boolean = False
            Dim addedProcessExit As Boolean = False
            Dim previousWarnings As List(Of String) = Nothing

            Try
                Dim kitRedactor As Sza.DiagnosticsKit.DiagnosticRedactor = CreateKitRedactor()
                Dim limits As LogLimits = CreateLogLimits()
                Dim resolvedDir As String = ""

                If Not String.IsNullOrEmpty(LogDirectoryOverride) Then
                    resolvedDir = Path.GetFullPath(LogDirectoryOverride)
                    Directory.CreateDirectory(resolvedDir)
                    If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(1)
                    previousWarnings = LogSessionDiagnostics.ReadPreviousWarnings(Path.Combine(resolvedDir, "current.log"))
                    If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(2)
                    acquiredSessionLog = New DiagnosticSessionLog(resolvedDir, Session_Log_Prefix, kitRedactor, limits, Max_Session_Files)
                Else
                    Dim exeDir As String = AppContext.BaseDirectory
                    If Not String.IsNullOrEmpty(exeDir) Then
                        Try
                            resolvedDir = Path.GetFullPath(exeDir)
                            Directory.CreateDirectory(resolvedDir)
                            If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(1)
                            previousWarnings = LogSessionDiagnostics.ReadPreviousWarnings(Path.Combine(resolvedDir, "current.log"))
                            If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(2)
                            acquiredSessionLog = New DiagnosticSessionLog(resolvedDir, Session_Log_Prefix, kitRedactor, limits, Max_Session_Files)
                        Catch
                            If InitializeFaultInjector IsNot Nothing Then Throw
                            acquiredSessionLog = Nothing
                        End Try
                    End If
                    If acquiredSessionLog Is Nothing Then
                        resolvedDir = Path.GetFullPath(FallbackLogDirectory())
                        Directory.CreateDirectory(resolvedDir)
                        previousWarnings = LogSessionDiagnostics.ReadPreviousWarnings(Path.Combine(resolvedDir, "current.log"))
                        acquiredSessionLog = New DiagnosticSessionLog(resolvedDir, Session_Log_Prefix, kitRedactor, limits, Max_Session_Files)
                    End If
                End If

                Dim sinkWriter As New SessionLogTextWriter(acquiredSessionLog)
#If NETFRAMEWORK Then
                acquiredListener = New TextWriterTraceListener(sinkWriter)
#Else
                ' Its own lock and its own redactor, never syncRoot (FMSWIN-1613): .NET calls a listener while it holds the
                ' process-wide trace lock, and Trace.Listeners.Add/Remove below take that lock while syncRoot is held.
                ' With syncRoot here the two orders met and froze the program at start.
                acquiredListener = New TextWriterTraceListener(New DiagnosticTextWriter(sinkWriter, New DiagnosticRedactor(), New Object()))
#End If

                If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(3)

#If NETFRAMEWORK Then
                Debug.Listeners.Add(acquiredListener)
#Else
                ' .NET has no Debug.Listeners; Debug.WriteLine routes through the
                ' shared Trace listener collection instead.
                Trace.Listeners.Add(acquiredListener)
#End If
                listenerAdded = True
                Trace.AutoFlush = True

                If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(4)

                If Not eventsAttached Then
                    If Not threadExceptionAttached Then
                        AddHandler Application.ThreadException, AddressOf OnThreadException
                        addedThreadException = True
                        threadExceptionAttached = True
                    End If
                    If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(7)

                    If crashSubscription IsNot Nothing AndAlso
                       String.Equals(crashLogDirectory, resolvedDir, StringComparison.OrdinalIgnoreCase) Then
                        acquiredCrashLog = crashLog
                        reusedCrashCapture = True
                    Else
                        acquiredCrashLog = New CrashLog(resolvedDir, kitRedactor, CrashLog.DefaultMaxBytes, CrashLog.DefaultKeptBytes)
                        acquiredCrashSubscription = CrashCapture.Install(acquiredCrashLog)
                    End If
                    If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(8)
                    If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(9)

                    If Not processExitAttached Then
                        AddHandler AppDomain.CurrentDomain.ProcessExit, AddressOf OnProcessExit
                        addedProcessExit = True
                        processExitAttached = True
                    End If
                    If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(10)
                    eventsAttached = True
                End If

                If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(5)

                ' The session header is the last thing that can fail; everything above is already
                ' acquired, so a failure here has to give all of it back.
                If InitializeFaultInjector IsNot Nothing Then InitializeFaultInjector(6)

                If previousWarnings IsNot Nothing Then
                    For Each warning In previousWarnings
                        acquiredSessionLog.WriteWarning(warning)
                    Next
                End If
                acquiredSessionLog.WriteInfo("============================================================")
                Using currentProcess As Process = Process.GetCurrentProcess()
                    acquiredSessionLog.WriteInfo("Session started: " & DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.ffff", Globalization.CultureInfo.InvariantCulture) &
                                                 "; PID=" & currentProcess.Id.ToString(Globalization.CultureInfo.InvariantCulture) &
                                                 "; role=" & MultiWindowPolicy.InstanceRoleName())
                    acquiredSessionLog.WriteInfo("Log file: " & acquiredSessionLog.CurrentLogPath)
                    ' MainModule works for a single-file publish, where Assembly.Location is empty.
                    acquiredSessionLog.WriteInfo("Executable: " & currentProcess.MainModule.FileName)
                End Using
                acquiredSessionLog.WriteInfo("Version: " & Assembly.GetExecutingAssembly().GetName().Version.ToString())
                acquiredSessionLog.WriteInfo("OS: " & Environment.OSVersion.ToString())
#If Not NETFRAMEWORK Then
                ' Ticket 182 L-8: identify the host even when no support bundle is requested.
                acquiredSessionLog.WriteInfo(HostingReport.BuildLiveStateLine(ProductNames.Full, Assembly.GetExecutingAssembly().GetName().Version.ToString()))
#End If
                ' Ticket 182 L-8: the runtime too, so a log says which of the two exes wrote it
                ' without anyone reading the file name (".NET 10.x" for the mainline, ".NET Framework 4.8.x").
                Try
#If NETFRAMEWORK Then
                    acquiredSessionLog.WriteInfo("Runtime: .NET Framework " & Environment.Version.ToString())
#Else
                    acquiredSessionLog.WriteInfo("Runtime: " & RuntimeInformation.FrameworkDescription)
#End If
                Catch
                End Try
                acquiredSessionLog.WriteInfo("64-bit OS: " & Environment.Is64BitOperatingSystem.ToString() & "; 64-bit process: " & Environment.Is64BitProcess.ToString())
                acquiredSessionLog.WriteInfo("Command line: " & Environment.CommandLine)

                If Not reusedCrashCapture AndAlso acquiredCrashSubscription IsNot Nothing Then
                    If crashSubscription IsNot Nothing Then
                        Try : crashSubscription.Dispose() : Catch : End Try
                    End If
                    crashSubscription = acquiredCrashSubscription
                    crashLog = acquiredCrashLog
                    crashLogDirectory = resolvedDir
                End If

                sessionLog = acquiredSessionLog
                logListener = acquiredListener
                logPathValue = acquiredSessionLog.CurrentLogPath
                isInitialized = True
                sessionLogUnavailableValue = False
            Catch ex As Exception
                ' Transactional rollback of acquired resources (057.S13-12).
                If addedProcessExit Then
                    Try : RemoveHandler AppDomain.CurrentDomain.ProcessExit, AddressOf OnProcessExit : Catch : End Try
                    processExitAttached = False
                End If
                If acquiredCrashSubscription IsNot Nothing Then
                    Try : acquiredCrashSubscription.Dispose() : Catch : End Try
                End If
                If addedThreadException Then
                    Try : RemoveHandler Application.ThreadException, AddressOf OnThreadException : Catch : End Try
                    threadExceptionAttached = False
                End If
                If addedProcessExit OrElse acquiredCrashSubscription IsNot Nothing OrElse addedThreadException Then
                    eventsAttached = False
                End If
                If listenerAdded AndAlso acquiredListener IsNot Nothing Then
                    Try
#If NETFRAMEWORK Then
                        Debug.Listeners.Remove(acquiredListener)
#Else
                        Trace.Listeners.Remove(acquiredListener)
#End If
                    Catch
                    End Try
                End If
                If acquiredListener IsNot Nothing Then
                    Try : acquiredListener.Dispose() : Catch : End Try
                End If
                If acquiredSessionLog IsNot Nothing Then
                    Try : acquiredSessionLog.Dispose() : Catch : End Try
                End If
                sessionLog = Nothing
                logListener = Nothing
                logPathValue = ""
                isInitialized = False
                sessionLogUnavailableValue = True
            End Try
        End SyncLock
    End Sub

    Public Sub WriteLine(message As String)
        SyncLock syncRoot
            If sessionLog Is Nothing Then Return

            Try
#If NETFRAMEWORK Then
                sessionLog.WriteInfo(message)
#Else
                sessionLog.WriteInfo(redactor.Redact(message))
#End If
            Catch
            End Try
        End SyncLock
    End Sub

    Public Sub LogMessage(message As String)
        WriteLine(message)
    End Sub

    Public Sub LogException(context As String, ex As Exception)
        If ex Is Nothing Then Return

        Dim details As String =
            context & " [" & ex.GetType().FullName & "] " & ex.Message &
            Environment.NewLine & ex.StackTrace

        If ex.InnerException IsNot Nothing Then
            details &= Environment.NewLine &
                "Inner: [" & ex.InnerException.GetType().FullName & "] " & ex.InnerException.Message &
                Environment.NewLine & ex.InnerException.StackTrace
        End If

        SyncLock syncRoot
            If sessionLog Is Nothing Then Return

            Try
#If NETFRAMEWORK Then
                sessionLog.WriteError(details)
#Else
                sessionLog.WriteError(redactor.Redact(details))
#End If
            Catch
            End Try
        End SyncLock
    End Sub

    Private Function CreateKitRedactor() As Sza.DiagnosticsKit.DiagnosticRedactor
#If NETFRAMEWORK Then
        Return Sza.DiagnosticsKit.DiagnosticRedactor.Default
#Else
        Return DiagnosticRedactor.KitRedactor
#End If
    End Function

    Private Function CreateLogLimits() As LogLimits
#If FMS_DEBUG_LOGGING Then
        Return New LogLimits With {
            .MaxFileBytes = Max_Log_Bytes,
            .HeadBytes = 4L * 1024L * 1024L,
            .TailBytes = 28L * 1024L * 1024L
        }
#Else
        Return New LogLimits With {
            .MaxFileBytes = Max_Log_Bytes
        }
#End If
    End Function

    ''' <summary>
    ''' Legacy rotation helper kept for existing unit tests (active sessions compact inside
    ''' Sza.DiagnosticsKit.DiagnosticSessionLog).
    ''' </summary>
    Friend Function RotateIfOversized(log_Path As String, Optional ops As ILogFileOps = Nothing) As Boolean
        Dim files As ILogFileOps = If(ops, RealLogFileOps.Instance)
        Try
            If String.IsNullOrEmpty(log_Path) Then Return False
            Dim folder As String = Path.GetDirectoryName(log_Path)
            If String.IsNullOrEmpty(folder) Then Return False
            Dim rolled As String = Path.Combine(folder, "previous.log")

            ' A rotation an earlier start could not finish is finished first. Nothing is overwritten
            ' or removed to do it: with previous.log in place the stranded data simply stays.
            CompleteStrandedRotations(folder, rolled, files)

            If Not files.Exists(log_Path) OrElse files.Length(log_Path) <= Max_Log_Bytes Then Return False

            Dim staging As String = Path.Combine(folder, Staging_Prefix & Guid.NewGuid().ToString("N"))
            Try
                files.Move(log_Path, staging)
            Catch
                Return False
            End Try

            Try
                Publish(staging, rolled, files)
                Return True
            Catch publishEx As Exception
                ' previous.log could not be replaced (locked, say). Put the data back as the
                ' current log when that name is still free - Move never overwrites, so a log
                ' another process has started meanwhile is untouched - and otherwise leave the
                ' staging file where it is for the next start to finish.
                Try
                    If Not files.Exists(log_Path) Then files.Move(staging, log_Path)
                Catch
                End Try
                Return False
            End Try
        Catch
            Return False
        End Try
    End Function

    Friend Const Staging_Prefix As String = "previous.log.rotating."

    Private Sub Publish(staging As String, rolled As String, files As ILogFileOps)
        If Not files.Exists(staging) Then
            Throw New FileNotFoundException("Staging file not found", staging)
        End If
        If Not files.Exists(rolled) Then
            Try
                files.Move(staging, rolled)
                Return
            Catch ex As IOException
                If Not files.Exists(rolled) Then Throw
            End Try
        End If
        Dim backup As String = rolled & ".replaced." & Guid.NewGuid().ToString("N")
        files.Replace(staging, rolled, backup)
        ' The replaced generation was ours to discard; failing to drop it only leaves it behind.
        Try : files.Delete(backup) : Catch : End Try
    End Sub

    Private Sub CompleteStrandedRotations(folder As String, rolled As String, files As ILogFileOps)
        For Each stranded As String In files.StagingFiles(folder, Staging_Prefix)
            Try
                If Not files.Exists(rolled) Then files.Move(stranded, rolled)
            Catch
                ' Retained: the next start tries again.
            End Try
        Next
    End Sub
    Private Const FILE_APPEND_DATA As UInteger = &H4UI
    Private Const SYNCHRONIZE As UInteger = &H100000UI
    Private Const FILE_SHARE_READ As UInteger = &H1UI
    Private Const FILE_SHARE_WRITE As UInteger = &H2UI
    Private Const OPEN_ALWAYS As UInteger = 4UI
    Private Const FILE_ATTRIBUTE_NORMAL As UInteger = &H80UI

    <DllImport("kernel32.dll", EntryPoint:="CreateFileW", SetLastError:=True,
                                               CharSet:=CharSet.Unicode)>
    Private Function CreateFileW(fileName As String, desiredAccess As UInteger, shareMode As UInteger,
                                 securityAttributes As IntPtr, creationDisposition As UInteger,
                                 flagsAndAttributes As UInteger, templateFile As IntPtr) As Microsoft.Win32.SafeHandles.SafeFileHandle
    End Function

    ''' <summary>
    ''' Legacy append-only opener kept for existing unit tests (active sessions use
    ''' Sza.DiagnosticsKit.DiagnosticSessionLog).
    ''' </summary>
    Friend Function OpenAppendOnly(log_Path As String) As Stream
        Dim handle As Microsoft.Win32.SafeHandles.SafeFileHandle =
            CreateFileW(log_Path, FILE_APPEND_DATA Or SYNCHRONIZE, FILE_SHARE_READ Or FILE_SHARE_WRITE,
                        IntPtr.Zero, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero)
        If handle.IsInvalid Then
            Dim errorCode As Integer = Marshal.GetLastWin32Error()
            handle.Dispose()
            Throw New IOException("Cannot open the log for appending: " & log_Path, New System.ComponentModel.Win32Exception(errorCode))
        End If
        Return New AppendOnlyFileStream(handle)
    End Function

    Private Function FallbackLogDirectory() As String
        Return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            App_name,
            Second_App_Name,
            "logs")
    End Function

    Private Function ResolveEarlyLogDirectory() As String
        If Not String.IsNullOrEmpty(LogDirectoryOverride) Then Return LogDirectoryOverride
        Dim exeDir As String = AppContext.BaseDirectory
        If Not String.IsNullOrEmpty(exeDir) AndAlso Not IsLikelyReadOnlyInstallDirectory(exeDir) Then
            Return exeDir
        End If
        Return FallbackLogDirectory()
    End Function

    Private Function IsLikelyReadOnlyInstallDirectory(dir As String) As Boolean
        If String.IsNullOrEmpty(dir) Then Return True
        Dim full As String = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        If full.IndexOf(Path.DirectorySeparatorChar & "WindowsApps" & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
           full.EndsWith(Path.DirectorySeparatorChar & "WindowsApps", StringComparison.OrdinalIgnoreCase) Then
            Return True
        End If
        For Each root As String In {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}
            If String.IsNullOrEmpty(root) Then Continue For
            Dim normRoot As String = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            If String.Equals(full, normRoot, StringComparison.OrdinalIgnoreCase) OrElse
               full.StartsWith(normRoot & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) Then
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>
    ''' Set by the main window: says on screen that something failed. Attaching ANY handler
    ''' to Application.ThreadException stops WinForms from showing its own dialog and keeps
    ''' the loop running, so an exception from a handler - a half-done move, a half-built
    ''' list - used to leave the app in whatever state it reached with nothing visible
    ''' (053 F-15). The log alone is not enough; the user has to know to look.
    ''' </summary>
    Friend UiFaultReporter As Action(Of Exception)

    Friend Sub NotifyUiFault(ex As Exception)
        Dim reporter As Action(Of Exception) = UiFaultReporter
        If reporter Is Nothing Then Return
        Try
            reporter(ex)
        Catch reportEx As Exception
            ' The reporter failing must not become a second fault on the same thread.
            LogException("UI fault reporter", reportEx)
        End Try
    End Sub

    Private Sub OnThreadException(sender As Object, e As Threading.ThreadExceptionEventArgs)
        LogException("UI thread exception", e.Exception)
        Dim targetCrash As CrashLog = Nothing
        SyncLock syncRoot
            targetCrash = crashLog
        End SyncLock
        If targetCrash IsNot Nothing Then
            targetCrash.Record(CrashKind.Contained, e.Exception)
        End If
        NotifyUiFault(e.Exception)
    End Sub

    Private Sub OnProcessExit(sender As Object, e As EventArgs)
        SyncLock syncRoot
            Try
                If sessionLog IsNot Nothing Then
                    Using currentProcess = Process.GetCurrentProcess()
                        sessionLog.WriteInfo("Session finished: " & DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.ffff", Globalization.CultureInfo.InvariantCulture) & "; PID=" & currentProcess.Id.ToString(Globalization.CultureInfo.InvariantCulture))
                    End Using
                End If
            Catch
            End Try

            Try
#If NETFRAMEWORK Then
                If logListener IsNot Nothing Then Debug.Listeners.Remove(logListener)
#Else
                If logListener IsNot Nothing Then Trace.Listeners.Remove(logListener)
#End If
            Catch
            End Try

            Try
                If logListener IsNot Nothing Then logListener.Close()
            Catch
            End Try

            Try
                If sessionLog IsNot Nothing Then sessionLog.Dispose()
                sessionLog = Nothing
            Catch
            End Try
        End SyncLock
    End Sub

    ''' <summary>Adapts Trace/Debug listener output into DiagnosticSessionLog entries.
    ''' On net48 (where DiagnosticTextWriter is compiled out) it buffers fragments until LF
    ''' with the same 64 KiB cap and omission marker; on net10 DiagnosticTextWriter already
    ''' buffers, tracks PEM state, redacts, and caps lines before calling WriteLine here.</summary>
    Private NotInheritable Class SessionLogTextWriter
        Inherits TextWriter

        Private ReadOnly sink As DiagnosticSessionLog
#If NETFRAMEWORK Then
        Private ReadOnly gate As New Object()
        Private ReadOnly pending As New StringBuilder()
        Private dropping As Boolean
        Private droppedBytes As Long
#End If

        Friend Sub New(sink As DiagnosticSessionLog)
            Me.sink = sink
        End Sub

        Public Overrides ReadOnly Property Encoding As Encoding
            Get
                Return New UTF8Encoding(False)
            End Get
        End Property

        Public Overrides Sub Write(value As String)
            If value Is Nothing Then Return
#If NETFRAMEWORK Then
            SyncLock gate
                For Each c As Char In value
                    If c = ChrW(10) Then
                        Dim line As String = pending.ToString().TrimEnd(ChrW(13))
                        sink.WriteInfo(If(dropping, DiagnosticMarkers.FormatOmitted(DiagnosticMarkers.ReasonOversizedUntrusted, droppedBytes), line))
                        pending.Clear()
                        dropping = False
                        droppedBytes = 0
                    Else
                        pending.Append(c)
                        droppedBytes += Encoding.UTF8.GetByteCount(c.ToString())
                        If pending.Length >= 65536 Then
                            Dim boundary As String = pending.ToString(pending.Length - 80, 80)
                            pending.Clear()
                            pending.Append(boundary)
                            dropping = True
                        End If
                    End If
                Next
            End SyncLock
#Else
            sink.WriteInfo(value)
#End If
        End Sub

        Public Overrides Sub Write(value As Char)
            Write(value.ToString())
        End Sub

        Public Overrides Sub WriteLine()
            Write(vbLf)
        End Sub

        Public Overrides Sub WriteLine(value As String)
#If NETFRAMEWORK Then
            Write(If(value, "") & vbLf)
#Else
            sink.WriteInfo(value)
#End If
        End Sub

        Public Overrides Sub Flush()
            ' DiagnosticSessionLog flushes every written entry; partial fragments stay buffered until LF.
        End Sub
    End Class

End Module

''' <summary>
''' A write-only stream over an append-only handle, calling WriteFile itself. Not a
''' FileStream around the handle: FileStream tracks its own position - net48 checks it
''' against the OS pointer before a write and throws once another process has appended,
''' and .NET writes at the tracked offset - and both assumptions are wrong for a file that
''' several processes append to. WriteFile on this handle always writes at EOF.
''' </summary>
Friend NotInheritable Class AppendOnlyFileStream
    Inherits Stream

    Private ReadOnly handle As Microsoft.Win32.SafeHandles.SafeFileHandle

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function WriteFile(file As Microsoft.Win32.SafeHandles.SafeFileHandle, buffer As Byte(),
                                      bytesToWrite As Integer, ByRef bytesWritten As Integer,
                                      overlapped As IntPtr) As Boolean
    End Function

    Friend Sub New(handle As Microsoft.Win32.SafeHandles.SafeFileHandle)
        Me.handle = handle
    End Sub

    Public Overrides ReadOnly Property CanRead As Boolean
        Get
            Return False
        End Get
    End Property

    Public Overrides ReadOnly Property CanSeek As Boolean
        Get
            Return False
        End Get
    End Property

    Public Overrides ReadOnly Property CanWrite As Boolean
        Get
            Return Not handle.IsClosed
        End Get
    End Property

    Public Overrides ReadOnly Property Length As Long
        Get
            Throw New NotSupportedException()
        End Get
    End Property

    Public Overrides Property Position As Long
        Get
            Throw New NotSupportedException()
        End Get
        Set(value As Long)
            Throw New NotSupportedException()
        End Set
    End Property

    Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
        If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
        If offset < 0 Then Throw New ArgumentOutOfRangeException(NameOf(offset))
        If count < 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
        If offset > buffer.Length OrElse count > buffer.Length - offset Then Throw New ArgumentException("The buffer range is invalid.")
        If handle.IsClosed Then Throw New ObjectDisposedException(NameOf(AppendOnlyFileStream))
        If count = 0 Then Return
        Dim chunk As Byte() = buffer
        If offset <> 0 OrElse count <> buffer.Length Then
            chunk = New Byte(count - 1) {}
            Array.Copy(buffer, offset, chunk, 0, count)
        End If
        Dim written As Integer = 0
        If Not WriteFile(handle, chunk, count, written, IntPtr.Zero) Then
            Throw New IOException("Writing the log failed.",
                                  New System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()))
        End If
        If written <> count Then Throw New IOException("The log write was incomplete.")
    End Sub

    Public Overrides Sub Flush()
        ' Nothing is buffered here: every Write is one WriteFile.
    End Sub

    Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
        Throw New NotSupportedException()
    End Function

    Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
        Throw New NotSupportedException()
    End Function

    Public Overrides Sub SetLength(value As Long)
        Throw New NotSupportedException()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then handle.Dispose()
        MyBase.Dispose(disposing)
    End Sub
End Class

''' <summary>The file operations the log rotation performs - injectable so each failure of the
''' rotation can be produced on demand (two rotators, a locked previous.log, a vanished staging).</summary>
Friend Interface ILogFileOps
    Function Exists(path As String) As Boolean
    Function Length(path As String) As Long
    Sub Move(source As String, destination As String)
    Sub Replace(source As String, destination As String, backup As String)
    Sub Delete(path As String)
    Function StagingFiles(folder As String, prefix As String) As IEnumerable(Of String)
End Interface

Friend NotInheritable Class RealLogFileOps
    Implements ILogFileOps

    Friend Shared ReadOnly Instance As New RealLogFileOps()

    Public Function Exists(path As String) As Boolean Implements ILogFileOps.Exists
        Return File.Exists(path)
    End Function

    Public Function Length(path As String) As Long Implements ILogFileOps.Length
        Return New FileInfo(path).Length
    End Function

    Public Sub Move(source As String, destination As String) Implements ILogFileOps.Move
        File.Move(source, destination)
    End Sub

    Public Sub Replace(source As String, destination As String, backup As String) Implements ILogFileOps.Replace
        File.Replace(source, destination, backup)
    End Sub

    Public Sub Delete(path As String) Implements ILogFileOps.Delete
        File.Delete(path)
    End Sub

    Public Function StagingFiles(folder As String, prefix As String) As IEnumerable(Of String) Implements ILogFileOps.StagingFiles
        Return Directory.GetFiles(folder, prefix & "*")
    End Function
End Class
