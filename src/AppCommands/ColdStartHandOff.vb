#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading

' APP-COMMANDS 0.4 item AC, the waiting client hand-off (FMSWIN-0720). A command that needs a program that is not
' running never turns the invoked process into that program: it starts the program as a separate process that holds
' none of its handles, waits until that instance can take a request, forwards the request exactly as to a running one
' and exits with the answer. Shared by the viewer and the Share Manager; the single-instance mutex of each program is
' the name everything here derives from.
Namespace AppCommands

    ''' <summary>What a caller sees of the first instance.</summary>
    Friend Enum InstanceState
        None
        Starting
        Listening
    End Enum

    Friend Enum HandOffResult
        Listening
        TimedOut
        StartFailed
    End Enum

    Friend Module ColdStartHandOff

        Private Const ReadySuffix As String = "-listening"
        Private Const StartLockSuffix As String = "-cold-start"
        Private Const PauseMs As Integer = 50

        ''' <summary>The environment variable a hand-off leaves for the program it starts.</summary>
        Friend Const EnvironmentMark As String = "FMS_COLD_START"
        Friend Const MarkPlain As String = "1"
        ''' <summary>A target follows in the request (<c>open</c>): the program does not bring back what it showed last.</summary>
        Friend Const MarkTargetFollows As String = "open"

        Private Const DETACHED_PROCESS As Integer = &H8

        ' The instance's announcement, held for the life of the process.
        Private announcement As EventWaitHandle

        ''' <summary>The mark this process was started with, or empty when a person or an ordinary launch started it.</summary>
        Friend Property StartedWith As String = String.Empty

        ' ---- the instance's side -------------------------------------------------------------------------------

        ''' <summary>Reads the mark once and removes it, so that a program this one starts does not inherit it.</summary>
        Friend Sub TakeMark()
            Try
                StartedWith = If(Environment.GetEnvironmentVariable(EnvironmentMark), String.Empty)
                Environment.SetEnvironmentVariable(EnvironmentMark, Nothing)
            Catch ex As Exception
                StartedWith = String.Empty
            End Try
        End Sub

        ''' <summary>Called just before the single-instance claim: from here on a caller knows an instance is coming and
        ''' waits for it instead of starting another.</summary>
        Friend Sub Announce(mutexName As String)
            Try
                announcement = New EventWaitHandle(False, EventResetMode.ManualReset, mutexName & ReadySuffix)
            Catch ex As Exception
                ' The signal of an elevated instance cannot be opened; that instance needs none from us.
                announcement = Nothing
            End Try
        End Sub

        ''' <summary>This process did not get the claim, or gave it back: it is not the instance.</summary>
        Friend Sub Withdraw()
            announcement?.Dispose()
            announcement = Nothing
        End Sub

        ''' <summary>The instance can take a request now.</summary>
        Friend Sub AnnounceListening()
            Try
                announcement?.Set()
            Catch ex As Exception
            End Try
        End Sub

        ' ---- the caller's side ---------------------------------------------------------------------------------

        ''' <summary>An instance that holds the claim and announces nothing (an older build, the x86 viewer, a second
        ''' window that outlived the first) counts as listening: it is asked as it always was.</summary>
        Friend Function Observe(mutexName As String) As InstanceState
            Try
                Dim ready As EventWaitHandle = Nothing
                If EventWaitHandle.TryOpenExisting(mutexName & ReadySuffix, ready) Then
                    Using ready
                        Return If(ready.WaitOne(0), InstanceState.Listening, InstanceState.Starting)
                    End Using
                End If
            Catch ex As UnauthorizedAccessException
                Return InstanceState.Listening
            Catch ex As Exception
                ' An unreadable signal is no signal: the claim decides.
            End Try
            Return If(ClaimExists(mutexName), InstanceState.Listening, InstanceState.None)
        End Function

        Private Function ClaimExists(mutexName As String) As Boolean
            Try
                Dim claim As Mutex = Nothing
                If Not Mutex.TryOpenExisting(mutexName, claim) Then Return False
                claim.Dispose()
                Return True
            Catch ex As UnauthorizedAccessException
                ' The claim of an elevated instance: it exists.
                Return True
            Catch ex As Exception
                Return False
            End Try
        End Function

        ''' <summary>
        ''' Brings an instance up and waits until it can take a request, inside the command's one bound. One caller
        ''' starts at a time (item AC.4): the others wait for the same instance. <paramref name="start"/> returns the
        ''' question "has that process ended?", or Nothing when it could not be started.
        ''' </summary>
        Friend Function EnsureListening(mutexName As String, start As Func(Of Func(Of Boolean)), deadlineMs As Long) As HandOffResult
            Dim look As Func(Of InstanceState) = Function() Observe(mutexName)
            If look() = InstanceState.Listening Then Return HandOffResult.Listening
            Dim startLock As Mutex = Nothing
            Try
                startLock = New Mutex(False, mutexName & StartLockSuffix)
            Catch ex As UnauthorizedAccessException
                ' Held by an elevated caller: the claim still lets only one instance stay.
            End Try
            Dim held As Boolean = False
            Try
                If startLock IsNot Nothing Then
                    Try
                        held = startLock.WaitOne(CInt(Math.Max(0L, deadlineMs - CommandRequest.MonotonicMs())))
                    Catch ex As AbandonedMutexException
                        held = True
                    End Try
                    If Not held Then Return HandOffResult.TimedOut
                End If
                Return AwaitListening(look, start, AddressOf CommandRequest.MonotonicMs, deadlineMs, Sub(ms) Thread.Sleep(ms))
            Finally
                If held Then startLock.ReleaseMutex()
                startLock?.Dispose()
            End Try
        End Function

        ''' <summary>One caller starts the program one time, however often it has to wait again: a second try answers
        ''' that it could not be started.</summary>
        Friend Function Once(start As Func(Of Func(Of Boolean))) As Func(Of Func(Of Boolean))
            Dim used As Boolean = False
            Return Function() As Func(Of Boolean)
                       If used Then Return Nothing
                       used = True
                       Return start()
                   End Function
        End Function

        ''' <summary>
        ''' The wait itself, over fakes in the tests. The program is started at most once, only while nothing holds or
        ''' announces the claim, and is never killed whatever the result (item AC.3).
        ''' </summary>
        Friend Function AwaitListening(look As Func(Of InstanceState), start As Func(Of Func(Of Boolean)),
                                       nowMs As Func(Of Long), deadlineMs As Long, pause As Action(Of Integer)) As HandOffResult
            Dim ended As Func(Of Boolean) = Nothing
            Do
                Dim state As InstanceState = look()
                If state = InstanceState.Listening Then Return HandOffResult.Listening
                If state = InstanceState.None Then
                    If ended Is Nothing Then
                        ended = start()
                        If ended Is Nothing Then Return HandOffResult.StartFailed
                    ElseIf ended() Then
                        ' It ended. One more look: another instance may have taken the claim in between.
                        If look() = InstanceState.None Then Return HandOffResult.StartFailed
                    End If
                End If
                If nowMs() >= deadlineMs Then Exit Do
                pause(PauseMs)
            Loop
            Return HandOffResult.TimedOut
        End Function

        ''' <summary>
        ''' Starts the program as its own process. No handle of this one is inherited, so a caller that reads this
        ''' process through a pipe gets its end of file when this process exits (item AC.2) - which
        ''' <c>Process.Start</c> without the shell does not give. Returns the question "has it ended?", or Nothing.
        ''' </summary>
        Friend Function StartDetached(exePath As String, arguments As String, mark As String) As Func(Of Boolean)
            Try
                Dim startup As New STARTUPINFO()
                startup.cb = Marshal.SizeOf(Of STARTUPINFO)()
                Dim info As New PROCESS_INFORMATION()
                Dim commandLine As New StringBuilder("""" & exePath & """")
                If Not String.IsNullOrEmpty(arguments) Then commandLine.Append(" "c).Append(arguments)
                Dim created As Boolean
                Environment.SetEnvironmentVariable(EnvironmentMark, mark)
                Try
                    created = CreateProcessW(exePath, commandLine, IntPtr.Zero, IntPtr.Zero, False, DETACHED_PROCESS,
                                             IntPtr.Zero, IO.Path.GetDirectoryName(exePath), startup, info)
                Finally
                    Environment.SetEnvironmentVariable(EnvironmentMark, Nothing)
                End Try
                If Not created Then Return Nothing
                CloseHandle(info.hThread)
                ' So the new window may come forward, as it did when this process was the one that showed it.
                AllowSetForegroundWindow(info.dwProcessId)
                ' The process handle lives as long as this short-lived caller does.
                Dim processHandle As IntPtr = info.hProcess
                Return Function() WaitForSingleObject(processHandle, 0) = 0
            Catch ex As Exception
                Return Nothing
            End Try
        End Function

        <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
        Private Structure STARTUPINFO
            Public cb As Integer
            Public lpReserved As String
            Public lpDesktop As String
            Public lpTitle As String
            Public dwX As Integer
            Public dwY As Integer
            Public dwXSize As Integer
            Public dwYSize As Integer
            Public dwXCountChars As Integer
            Public dwYCountChars As Integer
            Public dwFillAttribute As Integer
            Public dwFlags As Integer
            Public wShowWindow As Short
            Public cbReserved2 As Short
            Public lpReserved2 As IntPtr
            Public hStdInput As IntPtr
            Public hStdOutput As IntPtr
            Public hStdError As IntPtr
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure PROCESS_INFORMATION
            Public hProcess As IntPtr
            Public hThread As IntPtr
            Public dwProcessId As Integer
            Public dwThreadId As Integer
        End Structure

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
        Private Function CreateProcessW(applicationName As String, commandLine As StringBuilder,
                                        processAttributes As IntPtr, threadAttributes As IntPtr,
                                        <MarshalAs(UnmanagedType.Bool)> inheritHandles As Boolean,
                                        creationFlags As Integer, environmentBlock As IntPtr, currentDirectory As String,
                                        ByRef startupInfo As STARTUPINFO,
                                        ByRef processInformation As PROCESS_INFORMATION) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("kernel32.dll")>
        Private Function CloseHandle(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("kernel32.dll")>
        Private Function WaitForSingleObject(handle As IntPtr, milliseconds As Integer) As Integer
        End Function

        <DllImport("user32.dll")>
        Private Function AllowSetForegroundWindow(processId As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

    End Module

End Namespace
#End If
