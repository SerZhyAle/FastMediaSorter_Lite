Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Diagnostics
Imports System.Globalization
Imports System.Runtime.InteropServices
Imports System.Threading
Imports FastMediaSorterCompanion.AppCommands

''' <summary>
''' Lightweight, non-elevated, windowless recovery guard for <c>device restart</c> and <c>device shutdown</c>
''' (FMSWIN-0758, item 3). Started right before <c>InitiateSystemShutdownEx</c> as a transient self-spawn
''' (<c>--shutdown-guard</c>) that creates no WinForms/WPF/User32 window and asks Windows for the lowest
''' application shutdown priority (0x100). If the Share Manager stays alive (vetoed restart), the guard is
''' cancelled and exits immediately. If Windows closes the Share Manager anyway and later aborts the shutdown
''' while the session continues, the guard relaunches <c>FastMediaSorterCompanion.exe --tray</c>.
''' </summary>
Friend Module ShutdownRecoveryGuard

    Friend Const GuardSwitch As String = "--shutdown-guard"
    Friend Const CancelEventPrefix As String = "Local\FmsShutdownGuard_"
    Friend Const GuardShutdownLevel As UInteger = &H100UI
    Friend Const DefaultWatchSeconds As Integer = 90
    Friend Const MinWatchSeconds As Integer = 5
    Friend Const MaxWatchSeconds As Integer = 300
    Friend Const DefaultRelaunchDelayMs As Integer = 4000
    Friend Const DefaultRetryIntervalMs As Integer = 5000
    Friend Const DefaultStabilityMs As Integer = 3000
    Friend Const DefaultPollIntervalMs As Integer = 500

    Friend Structure GuardRequest
        Public ParentPid As Integer
        Public CancelEventName As String
        Public WatchSeconds As Integer
    End Structure

    Friend Enum GuardOutcome
        Cancelled = 0
        ParentStillRunning = 1
        AlreadyRunning = 2
        Relaunched = 3
        TimedOut = 4
    End Enum

    Friend Function BuildArguments(parentPid As Integer, cancelEventName As String,
                                   Optional watchSeconds As Integer = DefaultWatchSeconds) As String()
        Return {
            GuardSwitch,
            parentPid.ToString(CultureInfo.InvariantCulture),
            cancelEventName,
            watchSeconds.ToString(CultureInfo.InvariantCulture)
        }
    End Function

    Friend Function TryParseArgs(args As String(), ByRef request As GuardRequest) As Boolean
        request = New GuardRequest()
        If args Is Nothing OrElse args.Length <> 4 Then Return False
        If Not String.Equals(args(0), GuardSwitch, StringComparison.Ordinal) Then Return False
        Dim pid As Integer
        If Not Integer.TryParse(args(1), NumberStyles.None, CultureInfo.InvariantCulture, pid) OrElse pid <= 0 Then Return False
        Dim evName As String = args(2)
        If String.IsNullOrWhiteSpace(evName) OrElse Not evName.StartsWith(CancelEventPrefix, StringComparison.Ordinal) OrElse evName.Length > 128 Then Return False
        Dim watchSeconds As Integer
        If Not Integer.TryParse(args(3), NumberStyles.None, CultureInfo.InvariantCulture, watchSeconds) OrElse
           watchSeconds < MinWatchSeconds OrElse watchSeconds > MaxWatchSeconds Then Return False
        request = New GuardRequest With {.ParentPid = pid, .CancelEventName = evName, .WatchSeconds = watchSeconds}
        Return True
    End Function

    ''' <summary>Starts the transient windowless guard process right before a restart or shutdown call.</summary>
    Friend Function Start() As IShutdownRecoveryHandle
        Dim exePath As String = Environment.ProcessPath
        If String.IsNullOrWhiteSpace(exePath) Then Return Nothing
        Dim eventName As String = CancelEventPrefix & Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)
        Dim cancelEvent As New EventWaitHandle(False, EventResetMode.ManualReset, eventName)
        Dim child As Process = Nothing
        Try
            Dim psi As New ProcessStartInfo(exePath) With {
                .UseShellExecute = False,
                .CreateNoWindow = True
            }
            For Each arg As String In BuildArguments(Environment.ProcessId, eventName, DefaultWatchSeconds)
                psi.ArgumentList.Add(arg)
            Next
            child = Process.Start(psi)
            If child Is Nothing Then
                cancelEvent.Dispose()
                Return Nothing
            End If
            Return New ShutdownRecoveryHandle(cancelEvent, child)
        Catch ex As Exception
            Try : cancelEvent.Dispose() : Catch : End Try
            Try : child?.Dispose() : Catch : End Try
            AppFileLogger.LogException("Shutdown recovery guard: start failed", ex)
            Return Nothing
        End Try
    End Function

    ''' <summary>Early entry point called at the very top of <c>Program.Main</c> before any UI/WinForms/WPF
    ''' initialization so the guard process owns zero windows and receives no WM_ENDSESSION.</summary>
    Friend Function TryRunIfRequested(args As String()) As Boolean
        Dim request As New GuardRequest()
        If Not TryParseArgs(args, request) Then Return False
        Try
            SetProcessShutdownParameters(GuardShutdownLevel, 0UI)
        Catch
        End Try
        RunGuardProcess(request)
        Return True
    End Function

    Private Sub RunGuardProcess(request As GuardRequest)
        Dim exePath As String = Environment.ProcessPath
        If String.IsNullOrWhiteSpace(exePath) Then Return
        Dim cancelEvent As EventWaitHandle = Nothing
        Try
            cancelEvent = New EventWaitHandle(False, EventResetMode.ManualReset, request.CancelEventName)
            Dim watchMs As Long = CLng(request.WatchSeconds) * 1000L
            RunGuardCore(
                isCancelled:=Function() cancelEvent.WaitOne(0),
                isParentAlive:=Function() IsProcessAlive(request.ParentPid),
                isManagerRunning:=AddressOf IsManagerMutexHeld,
                tryLaunchAndVerify:=Function() TryLaunchTrayManager(exePath, cancelEvent),
                sleepMs:=Sub(ms) cancelEvent.WaitOne(ms),
                nowMs:=Function() Environment.TickCount64,
                watchMs:=watchMs,
                relaunchDelayMs:=DefaultRelaunchDelayMs,
                retryIntervalMs:=DefaultRetryIntervalMs,
                pollIntervalMs:=DefaultPollIntervalMs)
        Catch
        Finally
            Try : cancelEvent?.Dispose() : Catch : End Try
        End Try
    End Sub

    ''' <summary>Pure state machine of the comeback guard, tested with injected clocks and probes.</summary>
    Friend Function RunGuardCore(isCancelled As Func(Of Boolean),
                                 isParentAlive As Func(Of Boolean),
                                 isManagerRunning As Func(Of Boolean),
                                 tryLaunchAndVerify As Func(Of Boolean),
                                 sleepMs As Action(Of Integer),
                                 nowMs As Func(Of Long),
                                 watchMs As Long,
                                 relaunchDelayMs As Integer,
                                 retryIntervalMs As Integer,
                                 pollIntervalMs As Integer) As GuardOutcome
        Dim waitDeadline As Long = nowMs() + watchMs
        While nowMs() < waitDeadline
            If isCancelled() Then Return GuardOutcome.Cancelled
            If Not isParentAlive() Then Exit While
            Dim remaining As Long = waitDeadline - nowMs()
            If remaining <= 0L Then Exit While
            sleepMs(CInt(Math.Min(CLng(pollIntervalMs), remaining)))
        End While

        If isCancelled() Then Return GuardOutcome.Cancelled
        If isParentAlive() Then Return GuardOutcome.ParentStillRunning

        ' Parent exited without cancelling: wait briefly so a genuine reboot finishes tearing down the session.
        Dim delayUntil As Long = nowMs() + CLng(relaunchDelayMs)
        While nowMs() < delayUntil
            If isCancelled() Then Return GuardOutcome.Cancelled
            Dim remaining As Long = delayUntil - nowMs()
            If remaining <= 0L Then Exit While
            sleepMs(CInt(Math.Min(CLng(pollIntervalMs), remaining)))
        End While

        Dim relaunchDeadline As Long = nowMs() + watchMs
        While nowMs() < relaunchDeadline
            If isCancelled() Then Return GuardOutcome.Cancelled
            If isManagerRunning() Then Return GuardOutcome.AlreadyRunning
            If tryLaunchAndVerify() Then Return GuardOutcome.Relaunched
            Dim remaining As Long = relaunchDeadline - nowMs()
            If remaining <= 0L Then Exit While
            sleepMs(CInt(Math.Min(CLng(retryIntervalMs), remaining)))
        End While

        If isCancelled() Then Return GuardOutcome.Cancelled
        If isManagerRunning() Then Return GuardOutcome.AlreadyRunning
        Return GuardOutcome.TimedOut
    End Function

    Private Function IsProcessAlive(pid As Integer) As Boolean
        Try
            Using proc As Process = Process.GetProcessById(pid)
                Return Not proc.HasExited
            End Using
        Catch ex As ArgumentException
            Return False
        Catch ex As InvalidOperationException
            Return False
        Catch
            Return False
        End Try
    End Function

    Private Function IsManagerMutexHeld() As Boolean
        Dim existing As Mutex = Nothing
        Try
            If Mutex.TryOpenExisting(Program.MutexName, existing) Then
                existing.Dispose()
                Return True
            End If
            Return False
        Catch ex As UnauthorizedAccessException
            Return True
        Catch
            Return False
        End Try
    End Function

    Private Function TryLaunchTrayManager(exePath As String, cancelEvent As EventWaitHandle) As Boolean
        Try
            Dim psi As New ProcessStartInfo(exePath) With {
                .UseShellExecute = False,
                .CreateNoWindow = True
            }
            psi.ArgumentList.Add(Program.TrayFlag)
            Using launched As Process = Process.Start(psi)
                If launched Is Nothing Then Return False
                Dim deadline As Long = Environment.TickCount64 + CLng(DefaultStabilityMs)
                While Environment.TickCount64 < deadline
                    If cancelEvent.WaitOne(DefaultPollIntervalMs) Then Return False
                    If launched.HasExited Then Return IsManagerMutexHeld()
                End While
                Return Not launched.HasExited OrElse IsManagerMutexHeld()
            End Using
        Catch
            Return False
        End Try
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Function SetProcessShutdownParameters(dwLevel As UInteger, dwFlags As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    Private NotInheritable Class ShutdownRecoveryHandle
        Implements IShutdownRecoveryHandle

        Private _cancelEvent As EventWaitHandle
        Private _child As Process
        Private _cancelled As Boolean
        Private _disposed As Boolean

        Friend Sub New(cancelEvent As EventWaitHandle, child As Process)
            _cancelEvent = cancelEvent
            _child = child
        End Sub

        Public Sub Cancel() Implements IShutdownRecoveryHandle.Cancel
            If _disposed OrElse _cancelled Then Return
            _cancelled = True
            Try
                _cancelEvent?.Set()
            Catch
            End Try
            Try
                If _child IsNot Nothing AndAlso Not _child.HasExited Then
                    If Not _child.WaitForExit(200) Then
                        _child.Kill()
                    End If
                End If
            Catch
            End Try
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True
            Try : _cancelEvent?.Dispose() : Catch : End Try
            _cancelEvent = Nothing
            Try : _child?.Dispose() : Catch : End Try
            _child = Nothing
        End Sub

    End Class

End Module
