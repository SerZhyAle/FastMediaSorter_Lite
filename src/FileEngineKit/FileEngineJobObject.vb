Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Diagnostics
Imports System.Runtime.InteropServices
Imports Microsoft.Win32.SafeHandles

''' <summary>
''' Windows Job Object configured with JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE so spawned filedo.exe
''' child processes cannot outlive the host (WINDOWS-FILE-ENGINE v0.1 rule 8).
''' </summary>
Public NotInheritable Class FileEngineJobObject
    Implements IDisposable

    Private Const JobObjectExtendedLimitInformation As Integer = 9
    Private Const JobObjectLimitKillOnJobClose As UInteger = &H2000UI

    Private NotInheritable Class SafeJobObjectHandle
        Inherits SafeHandleZeroOrMinusOneIsInvalid

        Friend Sub New()
            MyBase.New(ownsHandle:=True)
        End Sub

        Protected Overrides Function ReleaseHandle() As Boolean
            Return CloseHandle(handle)
        End Function
    End Class

    <StructLayout(LayoutKind.Sequential)>
    Private Structure JOBOBJECT_BASIC_LIMIT_INFORMATION
        Public PerProcessUserTimeLimit As Long
        Public PerJobUserTimeLimit As Long
        Public LimitFlags As UInteger
        Public MinimumWorkingSetSize As UIntPtr
        Public MaximumWorkingSetSize As UIntPtr
        Public ActiveProcessLimit As UInteger
        Public Affinity As UIntPtr
        Public PriorityClass As UInteger
        Public SchedulingClass As UInteger
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure IO_COUNTERS
        Public ReadOperationCount As ULong
        Public WriteOperationCount As ULong
        Public OtherOperationCount As ULong
        Public ReadTransferCount As ULong
        Public WriteTransferCount As ULong
        Public OtherTransferCount As ULong
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        Public BasicLimitInformation As JOBOBJECT_BASIC_LIMIT_INFORMATION
        Public IoInfo As IO_COUNTERS
        Public ProcessMemoryLimit As UIntPtr
        Public JobMemoryLimit As UIntPtr
        Public PeakProcessMemoryUsed As UIntPtr
        Public PeakJobMemoryUsed As UIntPtr
    End Structure

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Shared Function CreateJobObjectW(lpJobAttributes As IntPtr, lpName As String) As SafeJobObjectHandle
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function SetInformationJobObject(
        hJob As SafeJobObjectHandle,
        jobObjectInfoClass As Integer,
        lpJobObjectInfo As IntPtr,
        cbJobObjectInfoLength As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function AssignProcessToJobObject(
        hJob As SafeJobObjectHandle,
        hProcess As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function TerminateJobObject(
        hJob As SafeJobObjectHandle,
        uExitCode As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Shared Function CloseHandle(hObject As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    Private _handle As SafeJobObjectHandle
    Private _disposed As Boolean

    Private Sub New(handle As SafeJobObjectHandle)
        _handle = handle
    End Sub

    Friend Shared ReadOnly Property ExtendedLimitInfoStructSize As Integer
        Get
            Return Marshal.SizeOf(GetType(JOBOBJECT_EXTENDED_LIMIT_INFORMATION))
        End Get
    End Property

    Public ReadOnly Property IsValid As Boolean
        Get
            Return Not _disposed AndAlso _handle IsNot Nothing AndAlso Not _handle.IsInvalid AndAlso Not _handle.IsClosed
        End Get
    End Property

    Public Shared Function TryCreateKillOnClose(ByRef job As FileEngineJobObject, Optional ByRef win32Error As Integer = 0) As Boolean
        job = Nothing
        win32Error = 0
        Dim handle As SafeJobObjectHandle = Nothing
        Try
            handle = CreateJobObjectW(IntPtr.Zero, Nothing)
            If handle Is Nothing OrElse handle.IsInvalid Then
                win32Error = Marshal.GetLastWin32Error()
                If handle IsNot Nothing Then handle.Dispose()
                Return False
            End If

            Dim info As New JOBOBJECT_EXTENDED_LIMIT_INFORMATION()
            info.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose

            Dim size As Integer = Marshal.SizeOf(GetType(JOBOBJECT_EXTENDED_LIMIT_INFORMATION))
            Dim buffer As IntPtr = Marshal.AllocHGlobal(size)
            Try
                Marshal.StructureToPtr(info, buffer, fDeleteOld:=False)
                If Not SetInformationJobObject(handle, JobObjectExtendedLimitInformation, buffer, CUInt(size)) Then
                    win32Error = Marshal.GetLastWin32Error()
                    handle.Dispose()
                    Return False
                End If
            Finally
                Marshal.FreeHGlobal(buffer)
            End Try

            job = New FileEngineJobObject(handle)
            Return True
        Catch ex As DllNotFoundException
            win32Error = -1
            If handle IsNot Nothing Then handle.Dispose()
            Return False
        Catch ex As EntryPointNotFoundException
            win32Error = -1
            If handle IsNot Nothing Then handle.Dispose()
            Return False
        End Try
    End Function

    Public Function TryAssignProcess(process As Process, Optional ByRef win32Error As Integer = 0) As Boolean
        win32Error = 0
        If Not IsValid OrElse process Is Nothing Then Return False
        Try
            If process.HasExited Then Return False
            Return TryAssignProcessHandle(process.Handle, win32Error)
        Catch ex As InvalidOperationException
            Return False
        Catch ex As System.ComponentModel.Win32Exception
            win32Error = ex.NativeErrorCode
            Return False
        End Try
    End Function

    Public Function TryAssignProcessHandle(processHandle As IntPtr, Optional ByRef win32Error As Integer = 0) As Boolean
        win32Error = 0
        If Not IsValid OrElse processHandle = IntPtr.Zero Then Return False
        If Not AssignProcessToJobObject(_handle, processHandle) Then
            win32Error = Marshal.GetLastWin32Error()
            Return False
        End If
        Return True
    End Function

    Public Function TryTerminate(exitCode As UInteger, Optional ByRef win32Error As Integer = 0) As Boolean
        win32Error = 0
        If Not IsValid Then Return False
        If Not TerminateJobObject(_handle, exitCode) Then
            win32Error = Marshal.GetLastWin32Error()
            Return False
        End If
        Return True
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        _disposed = True
        Dim h As SafeJobObjectHandle = _handle
        _handle = Nothing
        If h IsNot Nothing AndAlso Not h.IsClosed Then
            h.Dispose()
        End If
    End Sub

End Class
