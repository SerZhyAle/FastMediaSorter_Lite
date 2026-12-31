Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.NetworkInformation
Imports Microsoft.Win32

' PROGRAM-STATE 0.1 (FMSWIN-1629): the resident manager - the user's session, never a service (rule 3) - states how many
' folders are shared and how many devices are connected, for another program on the desktop (FileDO Commander) to show.
' The worker's status carries no live connection count, so devices are read from this PC's own TCP table.
Partial Friend NotInheritable Class TrayContext

    Private Const ProgramStateIntervalMs As Integer = 5000

    Private _programState As ProgramStateFile
    Private _programStateTimer As System.Windows.Forms.Timer
    Private _programStateBusy As Boolean
    Private _programStateStopped As Boolean
    Private _programStateFailureLogged As Boolean

    Private Sub StartProgramState()
        _programState = New ProgramStateFile(
            ProgramStateFile.PathFor(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                     If(Sza.ActivationKit.PackageInfo.IsPackaged, Sza.ActivationKit.PackageInfo.FamilyName, "")),
            Environment.ProcessId)
        _programStateTimer = New System.Windows.Forms.Timer With {.Interval = ProgramStateIntervalMs}
        AddHandler _programStateTimer.Tick, AddressOf OnProgramStateTick
        ' Session end is a clean exit too (rule 5), and it does not reach Dispose.
        AddHandler SystemEvents.SessionEnded, AddressOf OnProgramStateSessionEnded
        _programStateTimer.Start()
    End Sub

    Private Sub StopProgramState()
        If _programStateStopped OrElse _programState Is Nothing Then Return
        _programStateStopped = True
        RemoveHandler SystemEvents.SessionEnded, AddressOf OnProgramStateSessionEnded
        _programStateTimer.Stop()
        _programStateTimer.Dispose()
        Try
            _programState.Remove()
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.LogException("Program state: removing the file", ex)
        End Try
    End Sub

    Private Sub OnProgramStateSessionEnded(sender As Object, e As SessionEndedEventArgs)
        StopProgramState()
    End Sub

    Private Async Sub OnProgramStateTick(sender As Object, e As EventArgs)
        If _programStateBusy OrElse _programStateStopped Then Return
        _programStateBusy = True
        Try
            Dim status As WorkerStatus = Nothing
            If ServerFeatures.IsEnabled() AndAlso WorkerProcess.IsAvailable() Then status = Await ShareController.GetStatusAsync()
            If _programStateStopped OrElse _disposed Then Return
            Dim folders As Integer = 0
            Dim devices As Integer = 0
            If status IsNot Nothing AndAlso status.Running Then
                folders = If(status.Roots Is Nothing, 0, status.Roots.Count)
                Dim ports As New HashSet(Of Integer) From {status.ListenPort}
                If status.BroadcastEnabled Then ports.Add(status.BroadcastPort)
                devices = ProgramStateFile.CountDevices(EstablishedConnections(), ports)
            End If
            _programState.Publish(folders, devices, DateTime.UtcNow)
            _programStateFailureLogged = False
        Catch ex As Exception
            ' Once per run of failures: a reader that holds the file open must not fill the log every five seconds.
            If Not _programStateFailureLogged Then AppFileLogger.LogException("Program state: publishing", ex)
            _programStateFailureLogged = True
        Finally
            _programStateBusy = False
        End Try
    End Sub

    Private Shared Function EstablishedConnections() As IEnumerable(Of (Local As IPEndPoint, Remote As IPEndPoint))
        Return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections().
            Where(Function(c) c.State = TcpState.Established).
            Select(Function(c) (Local:=c.LocalEndPoint, Remote:=c.RemoteEndPoint))
    End Function

End Class
