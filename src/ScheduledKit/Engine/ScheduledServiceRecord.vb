Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security.Cryptography
Imports System.Security.Principal
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes

' FMSWIN-0953 (phase P1 of FMSWIN-0930): the store side of the Windows-service host of SCHEDULED-OPERATIONS 0.2 group J.
' service.json (formats section 9, rules 3 and 32), the service name of the design (CYRFLP-0259 section 14), the system's
' state of the named service (rule 33, design S1) and the origin check of rule 37. No service process and no
' registration here: those are FMSWIN-0954 and FMSWIN-0955.

''' <summary>Who runs the engine: a program in the person's session, or the person's own Windows service (rule 31).</summary>
Public Enum ScheduledHostMode
    ''' <summary>A program in the person's session; host.json says <c>kind</c> <c>app</c>.</summary>
    App = 0
    ''' <summary>The person's own Windows service; host.json says <c>kind</c> <c>service</c>.</summary>
    Service = 1
End Enum

''' <summary>Why a service-mode engine asks its service to stop (rules 36 and 37). None while it should keep running.</summary>
Public Enum ScheduledServiceStopReason
    ''' <summary>The service keeps running.</summary>
    None = 0
    ''' <summary>The program's scheduled-operations switch is off (rule 36): stop, keep the registration.</summary>
    ComponentOff = 1
    ''' <summary>The program that registered the service is gone (rule 37): stop with no failure.</summary>
    OriginGone = 2
End Enum

''' <summary>The system's state of a service, as far as rule 33 needs it.</summary>
Friend Enum ScheduledServiceRunState
    ''' <summary>The system does not know the service, or it could not be asked.</summary>
    Gone = 0
    Stopped = 1
    StartPending = 2
    StopPending = 3
    Running = 4
    ''' <summary>Paused, continue- or pause-pending: none of them hosts.</summary>
    Other = 5
End Enum

''' <summary>One answer of the service-state query.</summary>
Friend Structure ScheduledServiceStatus
    Friend State As ScheduledServiceRunState
    ''' <summary>SCM query error, distinct from the service's own exit code.</summary>
    Friend QueryError As Integer
    Friend Win32ExitCode As UInteger
    ''' <summary>The service's process id; 0 when it has none.</summary>
    Friend ProcessId As Integer
    ''' <summary>When the service's process started, local time, when the query could tell.</summary>
    Friend StartedAt As DateTime?

    Friend ReadOnly Property IsActive As Boolean
        Get
            Return State = ScheduledServiceRunState.Running OrElse State = ScheduledServiceRunState.StartPending
        End Get
    End Property
End Structure

''' <summary>Asks the system for the state of a named service. Tests supply a fake.</summary>
Friend Interface IScheduledServiceStateQuery
    Function Query(serviceName As String) As ScheduledServiceStatus
End Interface

''' <summary>The library's own <c>QueryServiceStatusEx</c> (design S1): an interactive user may query a service's state
''' without any right beyond connecting to the service control manager.</summary>
Friend NotInheritable Class ScheduledServiceStateQuery
    Implements IScheduledServiceStateQuery

    Private Const ScManagerConnect As UInteger = &H1UI
    Private Const ServiceQueryStatus As UInteger = &H4UI
    Private Const ServiceQueryConfig As UInteger = &H1UI
    Private Const ServiceConfigPreshutdownInfo As UInteger = 7UI
    Private Const ScStatusProcessInfo As Integer = 0
    Private Const ServiceStopped As UInteger = 1UI
    Private Const ServiceStartPending As UInteger = 2UI
    Private Const ServiceStopPending As UInteger = 3UI
    Private Const ServiceRunning As UInteger = 4UI

    <StructLayout(LayoutKind.Sequential)>
    Private Structure ServiceStatusProcess
        Public ServiceType As UInteger
        Public CurrentState As UInteger
        Public ControlsAccepted As UInteger
        Public Win32ExitCode As UInteger
        Public ServiceSpecificExitCode As UInteger
        Public CheckPoint As UInteger
        Public WaitHint As UInteger
        Public ProcessId As UInteger
        Public ServiceFlags As UInteger
    End Structure

    <DllImport("advapi32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, EntryPoint:="OpenSCManagerW")>
    Private Shared Function OpenSCManager(machineName As String, databaseName As String, access As UInteger) As IntPtr
    End Function

    <DllImport("advapi32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, EntryPoint:="OpenServiceW")>
    Private Shared Function OpenService(manager As IntPtr, serviceName As String, access As UInteger) As IntPtr
    End Function

    <DllImport("advapi32.dll", SetLastError:=True)>
    Private Shared Function QueryServiceStatusEx(service As IntPtr, infoLevel As Integer, ByRef buffer As ServiceStatusProcess,
                                                 bufferSize As Integer, ByRef bytesNeeded As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("advapi32.dll", EntryPoint:="QueryServiceConfig2W", ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function QueryServiceConfig2(service As IntPtr, infoLevel As UInteger, ByRef milliseconds As UInteger,
                                               bufferSize As UInteger, ByRef bytesNeeded As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("advapi32.dll", SetLastError:=True)>
    Private Shared Function CloseServiceHandle(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    Friend Shared ReadOnly Instance As New ScheduledServiceStateQuery()

    Friend Shared Function PreshutdownMilliseconds(serviceName As String, fallback As Integer) As Integer
        Dim manager As IntPtr = OpenSCManager(Nothing, Nothing, ScManagerConnect)
        If manager = IntPtr.Zero Then Return fallback
        Try
            Dim service As IntPtr = OpenService(manager, serviceName, ServiceQueryConfig)
            If service = IntPtr.Zero Then Return fallback
            Try
                Dim milliseconds As UInteger
                Dim needed As UInteger
                If QueryServiceConfig2(service, ServiceConfigPreshutdownInfo, milliseconds, 4UI, needed) AndAlso milliseconds > 0UI Then
                    Return CInt(Math.Min(milliseconds, CUInt(Integer.MaxValue)))
                End If
            Finally
                CloseServiceHandle(service)
            End Try
        Finally
            CloseServiceHandle(manager)
        End Try
        Return fallback
    End Function

    Public Function Query(serviceName As String) As ScheduledServiceStatus Implements IScheduledServiceStateQuery.Query
        Dim result As New ScheduledServiceStatus With {.State = ScheduledServiceRunState.Gone}
        If String.IsNullOrWhiteSpace(serviceName) Then Return result
        Dim manager As IntPtr = OpenSCManager(Nothing, Nothing, ScManagerConnect)
        If manager = IntPtr.Zero Then
            result.QueryError = Marshal.GetLastWin32Error()
            Return result
        End If
        Try
            Dim service As IntPtr = OpenService(manager, serviceName, ServiceQueryStatus)
            If service = IntPtr.Zero Then
                result.QueryError = Marshal.GetLastWin32Error()
                Return result
            End If
            Try
                Dim status As New ServiceStatusProcess()
                Dim needed As Integer
                If Not QueryServiceStatusEx(service, ScStatusProcessInfo, status, Marshal.SizeOf(Of ServiceStatusProcess)(), needed) Then
                    result.QueryError = Marshal.GetLastWin32Error()
                    Return result
                End If
                result.Win32ExitCode = status.Win32ExitCode
                Select Case status.CurrentState
                    Case ServiceStopped : result.State = ScheduledServiceRunState.Stopped
                    Case ServiceStartPending : result.State = ScheduledServiceRunState.StartPending
                    Case ServiceStopPending : result.State = ScheduledServiceRunState.StopPending
                    Case ServiceRunning : result.State = ScheduledServiceRunState.Running
                    Case Else : result.State = ScheduledServiceRunState.Other
                End Select
                result.ProcessId = If(status.ProcessId > CUInt(Integer.MaxValue), 0, CInt(status.ProcessId))
                result.StartedAt = ProcessStartOf(result.ProcessId)
            Finally
                CloseServiceHandle(service)
            End Try
        Finally
            CloseServiceHandle(manager)
        End Try
        Return result
    End Function

    Private Shared Function ProcessStartOf(processId As Integer) As DateTime?
        If processId <= 0 Then Return Nothing
        Try
            Using process As Diagnostics.Process = Diagnostics.Process.GetProcessById(processId)
                Return process.StartTime
            End Using
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse
                                   TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is NotSupportedException
            ' Another account's process, or one that just ended: the caller times the service from its first sight.
            Return Nothing
        End Try
    End Function
End Class

''' <summary>service.json (formats section 9): the one Windows service registered to host this store. It holds no secret.</summary>
Friend NotInheritable Class ScheduledServiceRecord
    Friend Const FileName As String = "service.json"
    Friend Const SupportedVersion As Integer = 1

    Friend Property Version As Integer = SupportedVersion
    Friend Property Product As String = ""
    Friend Property ServiceName As String = ""
    Friend Property Account As String = ""
    Friend Property Image As String = ""
    Friend Property Origin As String = ""
    Friend Property RegisteredAt As DateTime?

    ''' <summary>True when the file names a service (formats section 9: an absent serviceName names none).</summary>
    Friend ReadOnly Property NamesService As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(ServiceName)
        End Get
    End Property

    ''' <summary>The design's service name (CYRFLP-0259 section 14): <c>&lt;ProductId&gt;Scheduled_</c> and the first 8
    ''' lower-case hexadecimal digits of the SHA-256 of the SID's string form in UTF-8. A reader never derives it: it takes
    ''' <see cref="ServiceName"/> as written.</summary>
    Friend Shared Function ServiceNameFor(productId As String, sid As String) As String
        If String.IsNullOrWhiteSpace(productId) Then Throw New ArgumentException("A product id is required.", NameOf(productId))
        If String.IsNullOrWhiteSpace(sid) Then Throw New ArgumentException("A security identifier is required.", NameOf(sid))
        Dim digest As Byte() = SHA256.HashData(Encoding.UTF8.GetBytes(sid.Trim()))
        Return productId.Trim() & "Scheduled_" & Convert.ToHexString(digest, 0, 4).ToLowerInvariant()
    End Function

    ''' <summary>The SID of the account this process runs as.</summary>
    Friend Shared Function CurrentSid() As String
        Using identity As WindowsIdentity = WindowsIdentity.GetCurrent()
            Return If(identity.User?.Value, "")
        End Using
    End Function

    ''' <summary>Reads service.json without any lock (rule 4). Nothing when it is absent, unreadable or of a newer MAJOR.</summary>
    Friend Shared Function TryRead(folder As String) As ScheduledServiceRecord
        Dim file As String = Path.Combine(folder, FileName)
        Try
            If Not IO.File.Exists(file) Then Return Nothing
            Dim text As String
            Using stream As New FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete),
                  reader As New StreamReader(stream, Encoding.UTF8)
                text = reader.ReadToEnd()
            End Using
            Dim root As JsonObject = TryCast(JsonNode.Parse(text, New JsonNodeOptions With {.PropertyNameCaseInsensitive = True}), JsonObject)
            If root Is Nothing Then Return Nothing
            Dim version As Integer = ScheduledStoreFiles.ReadInteger(root, "version", 1)
            If version > SupportedVersion Then
                AppFileLogger.WriteLine("Scheduled operations: service.json is of a newer version and is not read")
                Return Nothing
            End If
            Return New ScheduledServiceRecord With {
                .Version = version,
                .Product = ScheduledStoreFiles.ReadText(root, "product"),
                .ServiceName = ScheduledStoreFiles.ReadText(root, "serviceName"),
                .Account = ScheduledStoreFiles.ReadText(root, "account"),
                .Image = ScheduledStoreFiles.ReadText(root, "image"),
                .Origin = ScheduledStoreFiles.ReadText(root, "origin"),
                .RegisteredAt = ScheduledJson.ParseTime(ScheduledStoreFiles.ReadText(root, "registeredAt"))}
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
            AppFileLogger.WriteLine("Scheduled operations: service.json could not be read (" & ex.GetType().Name & ")")
            Return Nothing
        End Try
    End Function

    ''' <summary>Writes service.json under the write lock (rules 3 and 8): the members this page names are patched into the
    ''' document as it is now, every other member is kept. False when the list is busy or the folder refuses the write.</summary>
    Friend Shared Function Write(folder As String, record As ScheduledServiceRecord) As Boolean
        If record Is Nothing Then Throw New ArgumentNullException(NameOf(record))
        Try
            Using ScheduledStoreFiles.AcquireWriteLock(folder)
                Dim file As String = Path.Combine(folder, FileName)
                Dim root As New JsonObject()
                If IO.File.Exists(file) Then
                    Try
                        Dim existing As JsonObject = TryCast(JsonNode.Parse(IO.File.ReadAllText(file, Encoding.UTF8),
                                                                            New JsonNodeOptions With {.PropertyNameCaseInsensitive = True}), JsonObject)
                        If existing IsNot Nothing Then
                            If ScheduledStoreFiles.ReadInteger(existing, "version", 1) > SupportedVersion Then Return False
                            root = existing
                        End If
                    Catch ex As JsonException
                        ' A damaged file is replaced whole: there is nothing of it to keep.
                    End Try
                End If
                Dim patch As New JsonObject From {
                    {"version", SupportedVersion}, {"product", record.Product}, {"serviceName", record.ServiceName},
                    {"account", record.Account}, {"image", record.Image}, {"origin", record.Origin},
                    {"registeredAt", ScheduledJson.FormatTime(record.RegisteredAt)}}
                ScheduledStoreFiles.MergeInto(root, patch)
                ScheduledStoreFiles.ReplaceText(file, ScheduledStoreFiles.ToText(root))
                Return True
            End Using
        Catch ex As ScheduledStoreBusyException
            AppFileLogger.WriteLine("Scheduled operations: service.json was not saved (the list is busy)")
            Return False
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.WriteLine("Scheduled operations: service.json was not saved (" & ex.GetType().Name & ")")
            Return False
        End Try
    End Function

    ''' <summary>Deletes service.json under the write lock (rules 3 and 32). True when the file is gone afterwards.</summary>
    Friend Shared Function Delete(folder As String) As Boolean
        Dim file As String = Path.Combine(folder, FileName)
        Try
            If Not IO.File.Exists(file) Then Return True
            Using ScheduledStoreFiles.AcquireWriteLock(folder)
                If IO.File.Exists(file) Then IO.File.Delete(file)
            End Using
            Return True
        Catch ex As ScheduledStoreBusyException
            AppFileLogger.WriteLine("Scheduled operations: service.json was not removed (the list is busy)")
            Return False
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.WriteLine("Scheduled operations: service.json was not removed (" & ex.GetType().Name & ")")
            Return False
        End Try
    End Function

    ''' <summary>The origin check of rule 37: the <c>origin</c> exe exists, or the SIBLING-INVOCATION record of the
    ''' registering program (its <c>product</c>, else <paramref name="fallbackProduct"/>) names an exe that exists.</summary>
    Friend Shared Function OriginPresent(record As ScheduledServiceRecord, fallbackProduct As String) As Boolean
        If record IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(record.Origin) AndAlso IO.File.Exists(record.Origin) Then Return True
        Dim product As String = If(record IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(record.Product), record.Product, fallbackProduct)
        Return ScheduledRegistry.InstalledExe(product).Length > 0
    End Function
End Class
