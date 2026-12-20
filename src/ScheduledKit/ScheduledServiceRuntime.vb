Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.ComponentModel
Imports System.Runtime.InteropServices
Imports System.Security.Principal
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Headless entry for a host's own Windows-service image. Call before any window or tray initialization.</summary>
Public NotInheritable Class ScheduledServiceRuntime
    Public Const ServiceSwitch As String = "--scheduled-service"
    Private Const StopControl As UInteger = 1UI
    Private Const InterrogateControl As UInteger = 4UI
    Private Const PreShutdownControl As UInteger = 15UI
    Private Const Stopped As UInteger = 1UI
    Private Const StartPending As UInteger = 2UI
    Private Const StopPending As UInteger = 3UI
    Private Const Running As UInteger = 4UI
    Private Const OwnProcess As UInteger = &H10UI
    Private Const AcceptStopAndPreShutdown As UInteger = &H101UI
    Private Const ErrorCallNotImplemented As UInteger = 120UI
    Private Const ErrorServiceSpecificError As UInteger = 1066UI
    Private Const DefaultPreShutdownMs As Integer = 10000
    ''' <summary>Registration sets this preshutdown allowance for draining an unattended transfer and FileDO.</summary>
    Public Const RecommendedPreShutdownMilliseconds As UInteger = 120000UI

    Private Shared _inService As Boolean
    Private Shared _storeFolder As String
    Private Shared _shutdownMilliseconds As Integer = DefaultPreShutdownMs

    ''' <summary>True from the service entry until its dispatcher returns.</summary>
    Public Shared ReadOnly Property IsServiceProcess As Boolean
        Get
            Return Volatile.Read(_inService)
        End Get
    End Property

    Friend Shared ReadOnly Property HelperStopGrace As TimeSpan
        Get
            Return TimeSpan.FromMilliseconds(Math.Min(30000, Math.Max(0, _shutdownMilliseconds \ 4)))
        End Get
    End Property

    ''' <summary>The installed program's directory, used for live feature settings when the service image is copied.</summary>
    Public Shared Function OriginDirectory() As String
        If Not IsServiceProcess Then Return AppContext.BaseDirectory
        Dim record As ScheduledServiceRecord = ScheduledServiceRecord.TryRead(If(_storeFolder, ScheduledStore.DefaultFolder()))
        Dim product As String = If(record IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(record.Product), record.Product, ScheduledElection.Product)
        Dim installed As String = ScheduledRegistry.InstalledExe(product)
        If installed.Length = 0 AndAlso record IsNot Nothing AndAlso IO.File.Exists(record.Origin) Then installed = record.Origin
        Return If(installed.Length = 0, "", IO.Path.GetDirectoryName(installed))
    End Function

    <UnmanagedFunctionPointer(CallingConvention.Winapi)>
    Private Delegate Sub ServiceMainCallback(argc As UInteger, argv As IntPtr)
    <UnmanagedFunctionPointer(CallingConvention.Winapi)>
    Private Delegate Function HandlerCallback(control As UInteger, eventType As UInteger, eventData As IntPtr, context As IntPtr) As UInteger

    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Private Structure ServiceTableEntry
        <MarshalAs(UnmanagedType.LPWStr)> Public Name As String
        Public Callback As ServiceMainCallback
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure ServiceStatus
        Public ServiceType As UInteger
        Public State As UInteger
        Public Controls As UInteger
        Public ExitCode As UInteger
        Public SpecificExitCode As UInteger
        Public Checkpoint As UInteger
        Public WaitHint As UInteger
    End Structure

    <DllImport("advapi32.dll", EntryPoint:="StartServiceCtrlDispatcherW", CharSet:=CharSet.Unicode, ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function StartServiceCtrlDispatcher(<[In]> table As ServiceTableEntry()) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function
    <DllImport("advapi32.dll", EntryPoint:="RegisterServiceCtrlHandlerExW", CharSet:=CharSet.Unicode, ExactSpelling:=True, SetLastError:=True)>
    Private Shared Function RegisterServiceCtrlHandlerEx(name As String, callback As HandlerCallback, context As IntPtr) As IntPtr
    End Function
    <DllImport("advapi32.dll", SetLastError:=True)>
    Private Shared Function SetServiceStatus(handle As IntPtr, ByRef status As ServiceStatus) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    Private ReadOnly storeFolder As String
    Private ReadOnly stopSignal As New ManualResetEventSlim(False)
    Private ReadOnly statusGate As New Object()
    Private ReadOnly mainCallback As ServiceMainCallback = AddressOf ServiceMain
    Private ReadOnly handler As HandlerCallback = AddressOf HandleControl
    Private statusHandle As IntPtr
    Private status As ServiceStatus
    Private result As Integer

    Private Sub New(storeFolder As String)
        Me.storeFolder = storeFolder
    End Sub

    ''' <summary>Runs --scheduled-service [--store folder] on the calling thread until the service stops.
    ''' Install the program's host and product id first, and return the resulting exit code from Main.</summary>
    Public Shared Function Run(args As String()) As Integer
        Dim folder As String = Nothing
        If Not TryParseArguments(args, folder) Then Return 87
        Dim runtime As New ScheduledServiceRuntime(folder)
        _storeFolder = folder
        Volatile.Write(_inService, True)
        Try
            Dim table = {New ServiceTableEntry With {.Name = "", .Callback = runtime.mainCallback}, New ServiceTableEntry()}
            If Not StartServiceCtrlDispatcher(table) Then
                Dim errorCode As Integer = Marshal.GetLastWin32Error()
                AppFileLogger.WriteLine("Scheduled service: dispatcher failed (" & errorCode.ToString() & ")")
                Return errorCode
            End If
            Return runtime.result
        Finally
            GC.KeepAlive(runtime)
            runtime.stopSignal.Dispose()
            Volatile.Write(_inService, False)
            _storeFolder = Nothing
            _shutdownMilliseconds = DefaultPreShutdownMs
        End Try
    End Function

    Friend Shared Function TryParseArguments(args As String(), ByRef folder As String) As Boolean
        folder = Nothing
        If args Is Nothing OrElse args.Length = 0 OrElse Not String.Equals(args(0), ServiceSwitch, StringComparison.OrdinalIgnoreCase) Then Return False
        If args.Length = 1 Then Return True
        If args.Length <> 3 OrElse Not String.Equals(args(1), "--store", StringComparison.OrdinalIgnoreCase) OrElse
           String.IsNullOrWhiteSpace(args(2)) OrElse Not IO.Path.IsPathFullyQualified(args(2)) Then Return False
        folder = args(2)
        Return True
    End Function

    Friend Shared Function IsStopControl(control As UInteger) As Boolean
        Return control = StopControl OrElse control = PreShutdownControl
    End Function

    Private Function HandleControl(control As UInteger, eventType As UInteger, eventData As IntPtr, context As IntPtr) As UInteger
        If IsStopControl(control) Then
            SyncLock statusGate
                If status.State = Running Then Report(StopPending, 0UI, 1UI)
                stopSignal.Set()
            End SyncLock
            Return 0UI
        End If
        If control = InterrogateControl Then Return 0UI
        Return ErrorCallNotImplemented
    End Function

    Private Sub ServiceMain(argc As UInteger, argv As IntPtr)
        Dim engineRetired As Boolean = False
        Try
            If argc = 0 OrElse argv = IntPtr.Zero Then Throw New InvalidOperationException("Missing service name.")
            Dim name As String = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv))
            statusHandle = RegisterServiceCtrlHandlerEx(name, handler, IntPtr.Zero)
            If statusHandle = IntPtr.Zero Then Throw New Win32Exception(Marshal.GetLastWin32Error())
            Report(StartPending, 0UI, 1UI)
            _shutdownMilliseconds = ScheduledServiceStateQuery.PreshutdownMilliseconds(name, DefaultPreShutdownMs)
            Report(StartPending, 0UI, 2UI)
            Using identity As WindowsIdentity = WindowsIdentity.GetCurrent()
                Dim sid As SecurityIdentifier = identity.User
                If sid Is Nothing OrElse sid.IsWellKnown(WellKnownSidType.LocalSystemSid) OrElse
                   sid.IsWellKnown(WellKnownSidType.LocalServiceSid) OrElse sid.IsWellKnown(WellKnownSidType.NetworkServiceSid) OrElse
                   sid.Value.StartsWith("S-1-5-80-", StringComparison.Ordinal) Then
                    Throw New InvalidOperationException("The service requires the person's account.")
                End If
            End Using
            Using session As New ScheduledKitSession(storeFolder, ScheduledHostMode.Service)
                AddHandler session.ServiceStopRequested, Sub(sender, e) stopSignal.Set()
                If session.Start() AndAlso session.ServiceStopReason = ScheduledServiceStopReason.None Then
                    Report(Running, 0UI, 0UI)
                    stopSignal.Wait()
                End If
                engineRetired = session.ServiceStopReason <> ScheduledServiceStopReason.None
                Report(StopPending, 0UI, 1UI)
                ' Give cancellation and journal draining most of the configured preshutdown allowance.
                Dim stopping As Task = session.StopOrderlyAsync(TimeSpan.FromMilliseconds(Math.Min(20000, _shutdownMilliseconds \ 4)))
                Dim checkpoint As UInteger = 1UI
                While Not stopping.Wait(TimeSpan.FromSeconds(1))
                    checkpoint += 1UI
                    Report(StopPending, 0UI, checkpoint)
                End While
                stopping.GetAwaiter().GetResult()
            End Using
        Catch ex As Exception
            result = If(engineRetired, 0, 1)
            AppFileLogger.WriteLine("Scheduled service: failed (" & ex.GetType().Name & ")")
        Finally
            If statusHandle <> IntPtr.Zero Then Report(Stopped, If(result = 0, 0UI, ErrorServiceSpecificError), 0UI)
        End Try
    End Sub

    Private Sub Report(state As UInteger, code As UInteger, checkpoint As UInteger)
        SyncLock statusGate
            status = New ServiceStatus With {.ServiceType = OwnProcess, .State = state,
                .Controls = If(state = Running, AcceptStopAndPreShutdown, 0UI), .ExitCode = code,
                .SpecificExitCode = If(code = ErrorServiceSpecificError, 1UI, 0UI), .Checkpoint = checkpoint,
                .WaitHint = If(state = StartPending OrElse state = StopPending, CUInt(_shutdownMilliseconds), 0UI)}
            If Not SetServiceStatus(statusHandle, status) Then
                AppFileLogger.WriteLine("Scheduled service: status report failed (" & Marshal.GetLastWin32Error().ToString() & ")")
            End If
        End SyncLock
    End Sub
End Class
