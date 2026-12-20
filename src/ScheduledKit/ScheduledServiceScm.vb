Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.ComponentModel
Imports System.Diagnostics
Imports System.Runtime.InteropServices
Imports System.Security.AccessControl
Imports System.Security.Principal
Imports System.Threading
Imports Microsoft.Win32.SafeHandles

Friend NotInheritable Class ScheduledServiceHandle
    Inherits SafeHandleZeroOrMinusOneIsInvalid

    Public Sub New()
        MyBase.New(True)
    End Sub

    <DllImport("advapi32.dll")>
    Private Shared Function CloseServiceHandle(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    Protected Overrides Function ReleaseHandle() As Boolean
        Return CloseServiceHandle(handle)
    End Function
End Class

''' <summary>The native SCM operations. Only registration and password change require elevation.</summary>
Friend NotInheritable Class ScheduledServiceScm
    Private Const ManagerConnect As UInteger = 1UI
    Private Const ManagerCreateService As UInteger = 2UI
    Private Const OwnProcess As UInteger = &H10UI
    Private Const AutoStart As UInteger = 2UI
    Private Const ErrorNormal As UInteger = 1UI
    Private Const NoChange As UInteger = &HFFFFFFFFUI
    Private Const QueryConfigAccess As UInteger = 1UI
    Private Const ChangeConfigAccess As UInteger = 2UI
    Private Const QueryStatusAccess As UInteger = 4UI
    Private Const StartAccess As UInteger = &H10UI
    Private Const StopAccess As UInteger = &H20UI
    Private Const DeleteAccess As UInteger = &H10000UI
    Private Const ReadControl As UInteger = &H20000UI
    Private Const WriteDac As UInteger = &H40000UI
    Private Const DaclSecurityInformation As UInteger = 4UI
    Private Const ConfigDescription As UInteger = 1UI
    Private Const ConfigFailureActions As UInteger = 2UI
    Private Const ConfigDelayedAutoStart As UInteger = 3UI
    Private Const ConfigFailureActionsFlag As UInteger = 4UI
    Private Const ConfigPreshutdown As UInteger = 7UI
    Private Const StopControl As UInteger = 1UI
    Private Const AlreadyRunning As Integer = 1056
    Private Const NotActive As Integer = 1062
    Private Const MarkedForDeletion As Integer = 1072
    Friend Const GrantMask As Integer = &H101B5
    Private Const ForbiddenMask As Integer = &HC0002

    <StructLayout(LayoutKind.Sequential)>
    Private Structure ServiceStatus
        Public ServiceType, State, Controls, ExitCode, ServiceExitCode, CheckPoint, WaitHint As UInteger
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure ServiceDescription
        Public Description As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure FailureAction
        Public ActionType As UInteger
        Public Delay As UInteger
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure FailureActions
        Public ResetPeriod As UInteger
        Public RebootMessage As IntPtr
        Public Command As IntPtr
        Public Count As UInteger
        Public Actions As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure ServiceConfig
        Public ServiceType, StartType, ErrorControl As UInteger
        Public BinaryPath, LoadOrderGroup As IntPtr
        Public TagId As UInteger
        Public Dependencies, StartName, DisplayName As IntPtr
    End Structure

    <DllImport("advapi32.dll", EntryPoint:="OpenSCManagerW", CharSet:=CharSet.Unicode, ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function OpenSCManager(machine As String, database As String, access As UInteger) As ScheduledServiceHandle
    End Function
    <DllImport("advapi32.dll", EntryPoint:="OpenServiceW", CharSet:=CharSet.Unicode, ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function OpenService(manager As ScheduledServiceHandle, name As String, access As UInteger) As ScheduledServiceHandle
    End Function
    <DllImport("advapi32.dll", EntryPoint:="CreateServiceW", CharSet:=CharSet.Unicode, ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function CreateService(manager As ScheduledServiceHandle, name As String, displayName As String,
        access As UInteger, serviceType As UInteger, startType As UInteger, errorControl As UInteger,
        image As String, group As String, tag As IntPtr, dependencies As String, account As String,
        password As IntPtr) As ScheduledServiceHandle
    End Function
    <DllImport("advapi32.dll", EntryPoint:="ChangeServiceConfigW", CharSet:=CharSet.Unicode, ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function ChangeServiceConfig(service As ScheduledServiceHandle, serviceType As UInteger, startType As UInteger,
        errorControl As UInteger, image As String, group As String, tag As IntPtr, dependencies As String,
        account As String, password As IntPtr, displayName As String) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("advapi32.dll", EntryPoint:="ChangeServiceConfig2W", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function ChangeServiceConfig2(service As ScheduledServiceHandle, level As UInteger,
                                                  info As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("advapi32.dll", EntryPoint:="QueryServiceConfigW", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function QueryServiceConfig(service As ScheduledServiceHandle, buffer As IntPtr, size As UInteger,
                                                ByRef needed As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("advapi32.dll", EntryPoint:="StartServiceW", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function StartService(service As ScheduledServiceHandle, count As UInteger, arguments As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("advapi32.dll", SetLastError:=True)>
    Private Shared Function ControlService(service As ScheduledServiceHandle, control As UInteger,
                                           ByRef status As ServiceStatus) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("advapi32.dll", SetLastError:=True)>
    Private Shared Function DeleteService(service As ScheduledServiceHandle) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("advapi32.dll", SetLastError:=True)>
    Private Shared Function QueryServiceObjectSecurity(service As ScheduledServiceHandle, info As UInteger,
        <Out> descriptor As Byte(), size As UInteger, ByRef needed As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("advapi32.dll", SetLastError:=True)>
    Private Shared Function SetServiceObjectSecurity(service As ScheduledServiceHandle, info As UInteger,
        <[In]> descriptor As Byte()) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    Private Sub New()
    End Sub

    Friend Shared Function GrantSddl(sid As SecurityIdentifier) As String
        Return "(A;;CCRPWPLCLOCRSD;;;" & sid.Value & ")"
    End Function

    Friend Shared Function AddGrant(descriptor As RawSecurityDescriptor, sid As SecurityIdentifier) As RawSecurityDescriptor
        Dim acl As RawAcl = descriptor.DiscretionaryAcl
        If acl Is Nothing Then Throw New InvalidOperationException("The service has no default DACL.")
        Dim grant As GenericAce = New RawSecurityDescriptor("D:" & GrantSddl(sid)).DiscretionaryAcl(0)
        Dim index As Integer = acl.Count
        For i As Integer = 0 To acl.Count - 1
            If (acl(i).AceFlags And AceFlags.Inherited) <> 0 Then
                index = i
                Exit For
            End If
        Next
        acl.InsertAce(index, grant)
        Return descriptor
    End Function

    Friend Shared Function HasExpectedGrant(descriptor As RawSecurityDescriptor, sid As SecurityIdentifier) As Boolean
        If descriptor.DiscretionaryAcl Is Nothing Then Return False
        Dim found As Boolean
        For Each entry As GenericAce In descriptor.DiscretionaryAcl
            Dim ace As CommonAce = TryCast(entry, CommonAce)
            If ace Is Nothing OrElse Not ace.SecurityIdentifier.Equals(sid) OrElse ace.AceQualifier <> AceQualifier.AccessAllowed Then Continue For
            If (ace.AccessMask And ForbiddenMask) <> 0 Then Return False
            If ace.AccessMask = GrantMask Then found = True
        Next
        Return found
    End Function

    Friend Shared Sub Register(name As String, displayName As String, imageCommand As String, account As String,
                               sid As SecurityIdentifier, password As IntPtr)
        Using manager As ScheduledServiceHandle = OpenManager(ManagerConnect Or ManagerCreateService)
            Dim access As UInteger = ChangeConfigAccess Or StartAccess Or DeleteAccess Or ReadControl Or WriteDac
            Using service As ScheduledServiceHandle = CreateService(manager, name, displayName, access,
                    OwnProcess, AutoStart, ErrorNormal, imageCommand, Nothing, IntPtr.Zero, Nothing, account, password)
                CheckHandle(service, "Could not create the scheduled operations service.")
                Try
                    Configure(service)
                    Dim descriptor As RawSecurityDescriptor = ReadDacl(service)
                    AddGrant(descriptor, sid)
                    Dim bytes(descriptor.BinaryLength - 1) As Byte
                    descriptor.GetBinaryForm(bytes, 0)
                    Check(SetServiceObjectSecurity(service, DaclSecurityInformation, bytes), "Could not set the service access rights.")
                    Dim actual As RawSecurityDescriptor = ReadDacl(service)
                    If Not HasExpectedGrant(actual, sid) OrElse Not SameAcl(descriptor.DiscretionaryAcl, actual.DiscretionaryAcl) Then
                        Throw New Win32Exception(13, "The service access rights did not read back correctly.")
                    End If
                    Start(service)
                    WaitForRunning(name)
                Catch
                    If Not DeleteService(service) Then
                        AppFileLogger.WriteLine("Scheduled service: registration rollback failed (" & Marshal.GetLastWin32Error().ToString() & ")")
                    End If
                    Throw
                End Try
            End Using
        End Using
    End Sub

    Friend Shared Function SameAcl(expected As RawAcl, actual As RawAcl) As Boolean
        If expected Is Nothing OrElse actual Is Nothing OrElse expected.Count <> actual.Count Then Return False
        Dim remaining As New List(Of GenericAce)(actual.Cast(Of GenericAce)())
        For Each entry As GenericAce In expected
            If Not remaining.Remove(entry) Then Return False
        Next
        Return True
    End Function

    Private Shared Sub Configure(service As ScheduledServiceHandle)
        SetConfig(service, ConfigDelayedAutoStart, 1UI)
        SetConfig(service, ConfigPreshutdown, ScheduledServiceRuntime.RecommendedPreShutdownMilliseconds)
        Dim description As IntPtr = Marshal.StringToHGlobalUni("Runs the person's scheduled file operations when they are not signed in.")
        Try
            SetConfig(service, ConfigDescription, New ServiceDescription With {.Description = description})
        Finally
            Marshal.FreeHGlobal(description)
        End Try
        Dim delays As UInteger() = {60000UI, 300000UI, 900000UI}
        Dim size As Integer = Marshal.SizeOf(Of FailureAction)()
        Dim actions As IntPtr = Marshal.AllocHGlobal(size * delays.Length)
        Try
            For i As Integer = 0 To delays.Length - 1
                Marshal.StructureToPtr(New FailureAction With {.ActionType = 1UI, .Delay = delays(i)}, IntPtr.Add(actions, size * i), False)
            Next
            SetConfig(service, ConfigFailureActions, New FailureActions With {.ResetPeriod = 86400UI,
                .Count = CUInt(delays.Length), .Actions = actions})
            SetConfig(service, ConfigFailureActionsFlag, 1UI)
        Finally
            Marshal.FreeHGlobal(actions)
        End Try
    End Sub

    Private Shared Sub SetConfig(Of T As Structure)(service As ScheduledServiceHandle, level As UInteger, info As T)
        Dim buffer As IntPtr = Marshal.AllocHGlobal(Marshal.SizeOf(Of T)())
        Try
            Marshal.StructureToPtr(info, buffer, False)
            Check(ChangeServiceConfig2(service, level, buffer), "Could not configure the scheduled operations service.")
        Finally
            Marshal.FreeHGlobal(buffer)
        End Try
    End Sub

    Private Shared Function ReadDacl(service As ScheduledServiceHandle) As RawSecurityDescriptor
        Dim needed As UInteger
        QueryServiceObjectSecurity(service, DaclSecurityInformation, Nothing, 0UI, needed)
        If needed = 0UI Then Throw New Win32Exception(Marshal.GetLastWin32Error(), "Could not read the service access rights.")
        Dim bytes(CInt(needed) - 1) As Byte
        Check(QueryServiceObjectSecurity(service, DaclSecurityInformation, bytes, CUInt(bytes.Length), needed), "Could not read the service access rights.")
        Return New RawSecurityDescriptor(bytes, 0)
    End Function

    ''' <summary>Refuse to manage a service whose actual account or command has changed.</summary>
    Friend Shared Sub VerifyConfiguration(name As String, sid As SecurityIdentifier, command As String)
        Using manager As ScheduledServiceHandle = OpenManager(ManagerConnect)
            Using service As ScheduledServiceHandle = OpenRequired(manager, name, QueryConfigAccess)
                VerifyConfiguration(service, sid, command)
            End Using
        End Using
    End Sub

    Private Shared Sub VerifyConfiguration(service As ScheduledServiceHandle, sid As SecurityIdentifier, command As String)
        Dim needed As UInteger
        QueryServiceConfig(service, IntPtr.Zero, 0UI, needed)
        If needed = 0UI Then Throw New Win32Exception(Marshal.GetLastWin32Error(), "Could not read the service configuration.")
        Dim buffer As IntPtr = Marshal.AllocHGlobal(CInt(needed))
        Try
            Check(QueryServiceConfig(service, buffer, needed, needed), "Could not read the service configuration.")
            Dim config As ServiceConfig = Marshal.PtrToStructure(Of ServiceConfig)(buffer)
            Dim name As String = Marshal.PtrToStringUni(config.StartName)
            If name.StartsWith(".\", StringComparison.Ordinal) Then name = Environment.MachineName & name.Substring(1)
            Dim actualSid As SecurityIdentifier = DirectCast(New NTAccount(name).Translate(GetType(SecurityIdentifier)), SecurityIdentifier)
            If config.ServiceType <> OwnProcess OrElse Not actualSid.Equals(sid) OrElse
               Not String.Equals(Marshal.PtrToStringUni(config.BinaryPath), command, StringComparison.OrdinalIgnoreCase) Then
                Throw New Win32Exception(13, "The service configuration no longer matches this list.")
            End If
        Finally
            Marshal.FreeHGlobal(buffer)
        End Try
    End Sub

    Friend Shared Sub UpdatePassword(name As String, sid As SecurityIdentifier, command As String, password As IntPtr)
        Using manager As ScheduledServiceHandle = OpenManager(ManagerConnect)
            Using service As ScheduledServiceHandle = OpenRequired(manager, name, QueryConfigAccess Or ChangeConfigAccess Or StartAccess)
                VerifyConfiguration(service, sid, command)
                Check(ChangeServiceConfig(service, NoChange, NoChange, NoChange, Nothing, Nothing, IntPtr.Zero,
                    Nothing, Nothing, password, Nothing), "Could not update the service password.")
                Start(service)
            End Using
        End Using
    End Sub

    Friend Shared Sub Start(name As String)
        Using manager As ScheduledServiceHandle = OpenManager(ManagerConnect)
            Using service As ScheduledServiceHandle = OpenRequired(manager, name, StartAccess)
                Start(service)
            End Using
        End Using
    End Sub

    Private Shared Sub Start(service As ScheduledServiceHandle)
        If StartService(service, 0UI, IntPtr.Zero) Then Return
        Dim code As Integer = Marshal.GetLastWin32Error()
        If code <> AlreadyRunning Then Throw New Win32Exception(code, "Could not start the scheduled operations service.")
    End Sub

    Private Shared Sub WaitForRunning(name As String)
        Dim clock As Stopwatch = Stopwatch.StartNew()
        Do
            Dim status As ScheduledServiceStatus = ScheduledServiceStateQuery.Instance.Query(name)
            If status.QueryError <> 0 Then Throw New Win32Exception(status.QueryError, "Could not read the service startup state.")
            If status.State = ScheduledServiceRunState.Running Then Return
            If status.State = ScheduledServiceRunState.Stopped Then
                Dim errorCode As Integer = If(status.Win32ExitCode = 0UI, NotActive,
                    CInt(Math.Min(status.Win32ExitCode, CUInt(Integer.MaxValue))))
                Throw New Win32Exception(errorCode, "The service stopped during startup.")
            End If
            If clock.ElapsedMilliseconds > ScheduledServiceRuntime.RecommendedPreShutdownMilliseconds Then
                Throw New Win32Exception(1460, "The scheduled operations service did not finish starting.")
            End If
            Thread.Sleep(200)
        Loop
    End Sub

    Friend Shared Sub StopAndWait(name As String)
        Dim clock As Stopwatch = Stopwatch.StartNew()
        Dim signalled As Boolean
        Using manager As ScheduledServiceHandle = OpenManager(ManagerConnect)
            Using service As ScheduledServiceHandle = OpenRequired(manager, name, StopAccess)
                Do
                    Dim status As ScheduledServiceStatus = ScheduledServiceStateQuery.Instance.Query(name)
                    If status.QueryError <> 0 Then Throw New Win32Exception(status.QueryError, "Could not query the service while stopping it.")
                    If status.State = ScheduledServiceRunState.Stopped Then Return
                    If Not signalled AndAlso status.State <> ScheduledServiceRunState.StartPending AndAlso
                       status.State <> ScheduledServiceRunState.StopPending Then
                        Dim ignored As New ServiceStatus()
                        If Not ControlService(service, StopControl, ignored) Then
                            Dim code As Integer = Marshal.GetLastWin32Error()
                            If code <> NotActive Then Throw New Win32Exception(code, "Could not stop the scheduled operations service.")
                        End If
                        signalled = True
                    End If
                    If clock.ElapsedMilliseconds > ScheduledServiceRuntime.RecommendedPreShutdownMilliseconds + 10000L Then
                        Throw New Win32Exception(1460, "The service did not finish stopping. Retry after its operation ends.")
                    End If
                    Thread.Sleep(200)
                Loop
            End Using
        End Using
    End Sub

    Friend Shared Sub Delete(name As String)
        Using manager As ScheduledServiceHandle = OpenManager(ManagerConnect)
            Using service As ScheduledServiceHandle = OpenService(manager, name, DeleteAccess)
                If service.IsInvalid Then
                    Dim code As Integer = Marshal.GetLastWin32Error()
                    If code = ScheduledServiceArguments.DoesNotExist OrElse code = MarkedForDeletion Then Return
                    Throw New Win32Exception(code, "Could not open the service for removal.")
                End If
                If Not DeleteService(service) Then
                    Dim code As Integer = Marshal.GetLastWin32Error()
                    If code <> MarkedForDeletion Then Throw New Win32Exception(code, "Could not remove the service.")
                End If
            End Using
        End Using
    End Sub

    Private Shared Function OpenManager(access As UInteger) As ScheduledServiceHandle
        Dim manager As ScheduledServiceHandle = OpenSCManager(Nothing, Nothing, access)
        CheckHandle(manager, "Could not open the Windows service manager.")
        Return manager
    End Function

    Private Shared Function OpenRequired(manager As ScheduledServiceHandle, name As String, access As UInteger) As ScheduledServiceHandle
        Dim service As ScheduledServiceHandle = OpenService(manager, name, access)
        CheckHandle(service, "Could not open the scheduled operations service.")
        Return service
    End Function

    Private Shared Sub CheckHandle(handle As ScheduledServiceHandle, message As String)
        If Not handle.IsInvalid Then Return
        Dim code As Integer = Marshal.GetLastWin32Error()
        handle.Dispose()
        Throw New Win32Exception(code, message)
    End Sub

    Private Shared Sub Check(success As Boolean, message As String)
        If Not success Then Throw New Win32Exception(Marshal.GetLastWin32Error(), message)
    End Sub
End Class
