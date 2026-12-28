Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Windows.Forms
Imports Sza.DiagnosticsKit

''' <summary>
''' Session file logger for the Share Manager: writes per-process companion-*.log files via
''' Sza.DiagnosticsKit.DiagnosticSessionLog (prefix "companion", live-writer retention protection,
''' write-time redaction, 10 sessions kept) beside the exe, falling back to
''' %LOCALAPPDATA%\FastMediaSorterCompanion when the install folder is read-only (e.g. MSIX).
''' Never throws - a logging failure must never break a share operation.
'''
''' Normal builds cap each session log at 16 MB; the debug-logging build (build.ps1 -DebugLogging)
''' keeps 64 MB so a days-long load study keeps its history. Legacy companion.log / companion.log.old
''' files are left untouched for backward compatibility with earlier releases.
''' </summary>
Public Module AppFileLogger

#If FMS_DEBUG_LOGGING Then
    Friend Const Max_Log_Bytes As Long = 64L * 1024L * 1024L
#Else
    Friend Const Max_Log_Bytes As Long = 16L * 1024L * 1024L
#End If

    Friend Const Session_Log_Prefix As String = "companion"
    Friend Const Max_Session_Files As Integer = DiagnosticSessionLog.DefaultMaxSessionFiles

    Private ReadOnly Gate As New Object()
    Private _redactor As New DiagnosticRedactor()
    Private _sessionLog As DiagnosticSessionLog
    Private _crashLog As CrashLog
    Private _crashLogDirectory As String = ""
    Private _crashSubscription As IDisposable
    Private _initialized As Boolean
    Private _sessionLogUnavailable As Boolean
    Private _processExitAttached As Boolean
    Private _logPathValue As String = ""
    Private _sessionHeader As String

    ''' <summary>Tests only: redirects session and crash logs into a scratch directory instead of beside the exe.</summary>
    Friend LogDirectoryOverride As String = Nothing

    Public ReadOnly Property IsReady As Boolean
        Get
            SyncLock Gate
                Return _initialized
            End SyncLock
        End Get
    End Property

    ''' <summary>True when Initialize attempted to create or attach a session log and failed,
    ''' so LogPackage can emit session_log=unavailable.</summary>
    Friend ReadOnly Property SessionLogUnavailable As Boolean
        Get
            SyncLock Gate
                Return _sessionLogUnavailable
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property CrashCaptureInstalled As Boolean
        Get
            SyncLock Gate
                Return _crashSubscription IsNot Nothing
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property CrashLogFilePath As String
        Get
            SyncLock Gate
                Return If(_crashLog IsNot Nothing, _crashLog.FilePath, "")
            End SyncLock
        End Get
    End Property

    ''' <summary>Where the active companion-*.log lives, or "" when uninitialized or unavailable.</summary>
    Public ReadOnly Property LogFilePath As String
        Get
            SyncLock Gate
                Return _logPathValue
            End SyncLock
        End Get
    End Property

    ''' <summary>Tests only: resets logger resolution, crash capture, and session state so tests run against isolated logs.</summary>
    Friend Sub ResetForTesting()
        SyncLock Gate
            If _processExitAttached Then
                Try : RemoveHandler AppDomain.CurrentDomain.ProcessExit, AddressOf OnProcessExit : Catch : End Try
                _processExitAttached = False
            End If
            If _crashSubscription IsNot Nothing Then
                Try : _crashSubscription.Dispose() : Catch : End Try
                _crashSubscription = Nothing
            End If
            _crashLog = Nothing
            _crashLogDirectory = ""
            If _sessionLog IsNot Nothing Then
                Try : _sessionLog.Dispose() : Catch : End Try
                _sessionLog = Nothing
            End If
            _redactor = New DiagnosticRedactor()
            _initialized = False
            _sessionLogUnavailable = False
            _logPathValue = ""
            _sessionHeader = Nothing
        End SyncLock
    End Sub

    ''' <summary>Tests only: detaches CrashCapture without resetting session log state.</summary>
    Friend Sub DetachCrashCaptureForTesting()
        SyncLock Gate
            If _crashSubscription IsNot Nothing Then
                Try : _crashSubscription.Dispose() : Catch : End Try
                _crashSubscription = Nothing
            End If
            _crashLog = Nothing
            _crashLogDirectory = ""
        End SyncLock
    End Sub

    ''' <summary>Installs CrashCapture early (before Initialize) without creating a session log or
    ''' touching the install directory. Returns True only when a new subscription is installed.</summary>
    Friend Function InstallEarlyCrashCapture() As Boolean
        SyncLock Gate
            If _crashSubscription IsNot Nothing Then Return False
            Try
                Dim dir As String = ResolveEarlyLogDirectory()
                If String.IsNullOrEmpty(dir) Then Return False
                Dim fullDir As String = Path.GetFullPath(dir)
                Dim targetCrashLog As New CrashLog(fullDir, DiagnosticRedactor.KitRedactor, CrashLog.DefaultMaxBytes, CrashLog.DefaultKeptBytes)
                _crashSubscription = CrashCapture.Install(targetCrashLog)
                _crashLog = targetCrashLog
                _crashLogDirectory = fullDir
                Return True
            Catch
                ' Crash capture setup must never block application startup.
                Return False
            End Try
        End SyncLock
    End Function

    ''' <summary>Records a contained or UI-thread exception into crash.log without throwing.</summary>
    Friend Function RecordCrash(kind As CrashKind, ex As Exception) As Boolean
        Dim target As CrashLog = Nothing
        SyncLock Gate
            target = _crashLog
        End SyncLock
        If target Is Nothing OrElse ex Is Nothing Then Return False
        Try
            Return target.Record(kind, ex)
        Catch
            Return False
        End Try
    End Function

    Public Sub Initialize()
        SyncLock Gate
            If _initialized Then Return

            Dim acquiredSessionLog As DiagnosticSessionLog = Nothing
            Dim acquiredCrashLog As CrashLog = Nothing
            Dim acquiredCrashSubscription As IDisposable = Nothing
            Dim reusedCrashCapture As Boolean = False
            Dim addedProcessExit As Boolean = False
            Dim previousWarnings As List(Of String) = Nothing

            Try
                Dim kitRedactor As Sza.DiagnosticsKit.DiagnosticRedactor = DiagnosticRedactor.KitRedactor
                Dim limits As LogLimits = CreateLogLimits()
                Dim resolvedDir As String = ""

                If Not String.IsNullOrEmpty(LogDirectoryOverride) Then
                    resolvedDir = Path.GetFullPath(LogDirectoryOverride)
                    Directory.CreateDirectory(resolvedDir)
                    previousWarnings = LogSessionDiagnostics.ReadPreviousWarnings(Path.Combine(resolvedDir, "companion.log"))
                    acquiredSessionLog = New DiagnosticSessionLog(resolvedDir, Session_Log_Prefix, kitRedactor, limits, Max_Session_Files)
                Else
                    Dim exeDir As String = ExecutableDirectory()
                    If Not String.IsNullOrEmpty(exeDir) Then
                        Try
                            resolvedDir = Path.GetFullPath(exeDir)
                            Directory.CreateDirectory(resolvedDir)
                            previousWarnings = LogSessionDiagnostics.ReadPreviousWarnings(Path.Combine(resolvedDir, "companion.log"))
                            acquiredSessionLog = New DiagnosticSessionLog(resolvedDir, Session_Log_Prefix, kitRedactor, limits, Max_Session_Files)
                        Catch
                            acquiredSessionLog = Nothing
                        End Try
                    End If
                    If acquiredSessionLog Is Nothing Then
                        resolvedDir = Path.GetFullPath(FallbackLogDirectory())
                        Directory.CreateDirectory(resolvedDir)
                        previousWarnings = LogSessionDiagnostics.ReadPreviousWarnings(Path.Combine(resolvedDir, "companion.log"))
                        acquiredSessionLog = New DiagnosticSessionLog(resolvedDir, Session_Log_Prefix, kitRedactor, limits, Max_Session_Files)
                    End If
                End If

                If _crashSubscription IsNot Nothing AndAlso
                   String.Equals(_crashLogDirectory, resolvedDir, StringComparison.OrdinalIgnoreCase) Then
                    acquiredCrashLog = _crashLog
                    reusedCrashCapture = True
                Else
                    acquiredCrashLog = New CrashLog(resolvedDir, kitRedactor, CrashLog.DefaultMaxBytes, CrashLog.DefaultKeptBytes)
                    acquiredCrashSubscription = CrashCapture.Install(acquiredCrashLog)
                End If

                If Not _processExitAttached Then
                    AddHandler AppDomain.CurrentDomain.ProcessExit, AddressOf OnProcessExit
                    addedProcessExit = True
                    _processExitAttached = True
                End If

                If previousWarnings IsNot Nothing Then
                    For Each warning As String In previousWarnings
                        acquiredSessionLog.WriteWarning(warning)
                    Next
                End If

                Using process = Diagnostics.Process.GetCurrentProcess()
                    _sessionHeader = "Session started: " & DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.ffff", Globalization.CultureInfo.InvariantCulture) & "; PID=" & process.Id.ToString(Globalization.CultureInfo.InvariantCulture) & "; version=" & VersionText()
                End Using
                acquiredSessionLog.WriteInfo(_sessionHeader)

                If Not reusedCrashCapture AndAlso acquiredCrashSubscription IsNot Nothing Then
                    If _crashSubscription IsNot Nothing Then
                        Try : _crashSubscription.Dispose() : Catch : End Try
                    End If
                    _crashSubscription = acquiredCrashSubscription
                    _crashLog = acquiredCrashLog
                    _crashLogDirectory = resolvedDir
                End If

                _sessionLog = acquiredSessionLog
                _logPathValue = acquiredSessionLog.CurrentLogPath
                _initialized = True
                _sessionLogUnavailable = False
            Catch
                If addedProcessExit Then
                    Try : RemoveHandler AppDomain.CurrentDomain.ProcessExit, AddressOf OnProcessExit : Catch : End Try
                    _processExitAttached = False
                End If
                If acquiredCrashSubscription IsNot Nothing Then
                    Try : acquiredCrashSubscription.Dispose() : Catch : End Try
                End If
                If acquiredSessionLog IsNot Nothing Then
                    Try : acquiredSessionLog.Dispose() : Catch : End Try
                End If
                _sessionLog = Nothing
                _logPathValue = ""
                _initialized = False
                _sessionLogUnavailable = True
            End Try
        End SyncLock
    End Sub

    ''' <summary>The build that writes this log. It rides in the session header, which DiagnosticSessionLog
    ''' keeps in the head across compaction, so every file of the log says which build wrote it.</summary>
    Friend Function VersionText() As String
        Try
            Dim v As String = Application.ProductVersion
            Return If(String.IsNullOrEmpty(v), "unknown", v)
        Catch
            Return "unknown"
        End Try
    End Function

    Private Sub OnProcessExit(sender As Object, e As EventArgs)
        SyncLock Gate
            Try
                If _sessionLog IsNot Nothing Then
                    Using process = Diagnostics.Process.GetCurrentProcess()
                        _sessionLog.WriteInfo("Session finished: " & DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.ffff", Globalization.CultureInfo.InvariantCulture) & "; PID=" & process.Id.ToString(Globalization.CultureInfo.InvariantCulture))
                    End Using
                End If
            Catch
            End Try
            Try
                If _sessionLog IsNot Nothing Then _sessionLog.Dispose()
                _sessionLog = Nothing
            Catch
            End Try
        End SyncLock
    End Sub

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

    Private Function ExecutableDirectory() As String
        Dim exeDir As String = ""
        Try
            exeDir = Path.GetDirectoryName(Application.ExecutablePath)
        Catch
            exeDir = ""
        End Try
        If String.IsNullOrEmpty(exeDir) Then
            Try : exeDir = AppContext.BaseDirectory : Catch : exeDir = "" : End Try
        End If
        Return exeDir
    End Function

    Private Function FallbackLogDirectory() As String
        Return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FastMediaSorterCompanion")
    End Function

    Private Function ResolveEarlyLogDirectory() As String
        If Not String.IsNullOrEmpty(LogDirectoryOverride) Then Return LogDirectoryOverride
        Dim exeDir As String = ExecutableDirectory()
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

    Private Sub WriteEntry(isError As Boolean, message As String)
        Try
            SyncLock Gate
                If Not _initialized AndAlso Not _sessionLogUnavailable Then
                    Initialize()
                End If
                If _sessionLog Is Nothing Then Return
                Dim cleaned As String = _redactor.Redact(message)
                If isError Then
                    _sessionLog.WriteError(cleaned)
                Else
                    _sessionLog.WriteInfo(cleaned)
                End If
            End SyncLock
        Catch
        End Try
    End Sub

    Public Sub WriteLine(message As String)
        WriteEntry(False, message)
    End Sub

    ''' <summary>One line with a time stamp: a state a person may be asked about later ("what did the
    ''' tray say at 19:06"), logged when it changes.</summary>
    Public Sub LogStamped(message As String)
        WriteLine(Stamp() & " " & message)
    End Sub

    ''' <summary>A caught exception, whole, with a time stamp and what was being done.</summary>
    Public Sub LogException(context As String, ex As Exception)
        If ex Is Nothing Then
            WriteLine(Stamp() & " " & context)
            Return
        End If
        WriteEntry(True, Stamp() & " " & context & ": " & ex.ToString())
    End Sub

    Private Function Stamp() As String
        Return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Globalization.CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Legacy rotation helper kept for backward compatibility (active sessions compact inside
    ''' Sza.DiagnosticsKit.DiagnosticSessionLog).</summary>
    Friend Function RotateIfOversized(logPath As String) As Boolean
        Try
            Dim info As New FileInfo(logPath)
            If Not info.Exists OrElse info.Length <= Max_Log_Bytes Then Return False
            Dim older As String = logPath & ".old"
            If File.Exists(older) Then File.Delete(older)
            File.Move(logPath, older)
            Return True
        Catch
            Return False
        End Try
    End Function

End Module
