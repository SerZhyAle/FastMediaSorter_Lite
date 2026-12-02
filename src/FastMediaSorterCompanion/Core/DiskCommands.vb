Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The shared-disk commands and the one way each of them runs (ticket FMSWIN-0400, slice 11-G2). No window
''' type: the old disks window and the kit page both run them. Nothing is asked here - what to ask, and when, is the
''' caller's; the worker round trips are <see cref="DiskOperations"/>.</summary>
Friend NotInheritable Class DiskCommands

    Private ReadOnly _source As DiskListSource
    Private ReadOnly _reload As Func(Of Task)

    ''' <summary>A run has begun; <see cref="DiskListSource.IsBusy"/> is already True.</summary>
    Friend Event RunStarted()

    ''' <summary>The command of a run threw. Raised before the reload, while the list still shows what the command saw.
    ''' A failed reload does not raise it.</summary>
    Friend Event RunFailed(problem As Exception)

    ''' <summary>A run is over: not busy, and <see cref="DiskListSource.LastFailure"/> holds its failure.</summary>
    Friend Event RunEnded()

    Friend Sub New(source As DiskListSource)
        Me.New(source, Function() source.Load(CancellationToken.None))
    End Sub

    ''' <param name="reload">The one read after a command; the old window gives its own, which also draws.</param>
    Friend Sub New(source As DiskListSource, reload As Func(Of Task))
        _source = source
        _reload = reload
    End Sub

    ''' <summary>One run: busy, the command, then one reload whether or not it succeeded - a change may have partly
    ''' succeeded or timed out. A run asked for while another is in flight is dropped. A failure is not thrown, it is
    ''' left in <see cref="DiskListSource.LastFailure"/>.</summary>
    Friend Async Function RunAsync(operation As Func(Of Task)) As Task
        If _source.IsBusy Then Return
        _source.IsBusy = True
        _source.LastFailure = ""
        RaiseEvent RunStarted()
        Dim errorText As String = ""
        Try
            Await operation()
        Catch ex As Exception
            errorText = DiskSharing.FailureText(ex)
            RaiseEvent RunFailed(ex)
        End Try
        ' Mutations may have partially succeeded or timed out. Always reconcile live state.
        Try
            Await _reload()
        Catch ex As Exception
            errorText &= " " & DiskSharing.FailureText(ex)
        Finally
            _source.LastFailure = errorText.Trim()
            _source.IsBusy = False
            RaiseEvent RunEnded()
        End Try
    End Function

    ''' <summary>Adds a .fdd file to the share, not opened. The worker's record, or Nothing when the registration failed
    ''' or the run was dropped.</summary>
    Friend Async Function RegisterAsync(path As String, name As String, asReadOnly As Boolean) As Task(Of SharedDisk)
        Dim registered As SharedDisk = Nothing
        Await RunAsync(Async Function()
                           registered = Await RegisterStepAsync(path, name, asReadOnly)
                       End Function)
        Return registered
    End Function

    ''' <summary>Opens a disk, see <see cref="OpenStepAsync"/>. Nothing when it failed or the run was dropped.</summary>
    Friend Async Function OpenAsync(disk As SharedDisk, password As String, letter As String, serverRunning As Boolean,
                                    Optional forgetPassword As Action = Nothing) As Task(Of SharedDisk)
        Dim opened As SharedDisk = Nothing
        Await RunAsync(Async Function()
                           opened = Await OpenStepAsync(disk, password, letter, serverRunning, forgetPassword)
                       End Function)
        Return opened
    End Function

    Friend Function CloseAsync(disk As SharedDisk, force As Boolean) As Task
        Return RunAsync(Function() DiskOperations.CloseAsync(disk, force))
    End Function

    ''' <summary>Takes the disk out of the share; the .fdd file stays.</summary>
    Friend Function RemoveAsync(disk As SharedDisk) As Task
        Return RunAsync(Function() DiskOperations.UnshareAsync(disk))
    End Function

    ''' <param name="forgetPassword">Clears the caller's secret field, whatever the worker answered.</param>
    Friend Function AutostartOnAsync(disk As SharedDisk, password As String,
                                     Optional forgetPassword As Action = Nothing) As Task
        Return RunAsync(Async Function()
                            Try
                                Await DiskOperations.EnableAutostartAsync(disk, password)
                            Finally
                                forgetPassword?.Invoke()
                            End Try
                        End Function)
    End Function

    Friend Function AutostartOffAsync(disk As SharedDisk) As Task
        Return RunAsync(Function() DiskOperations.DisableAutostartAsync(disk))
    End Function

    ' The two steps below have no run of their own and throw. They serve a caller that registers and then opens inside
    ' ONE run, so that one reload follows both and a failed open does not read as a failed registration.

    ''' <summary>The registration alone.</summary>
    Friend Shared Async Function RegisterStepAsync(path As String, name As String, asReadOnly As Boolean) As Task(Of SharedDisk)
        Dim response As WorkerResponse = Await DiskSharing.SendAsync(New WorkerRequest With {
            .type = "disk-share", .action = "share", .containerPath = path,
            .rootName = name.Trim(), .readOnly = asReadOnly})
        DiskSharing.RequireSuccess(response)
        If response.Disk Is Nothing Then Throw New IOException("Missing registered disk record.")
        Return response.Disk
    End Function

    ''' <summary>The open alone. The caller's password field is cleared as soon as the open is over, whatever the
    ''' answer; a drive letter (empty for none) is attached only to a disk that opened.</summary>
    Friend Shared Async Function OpenStepAsync(disk As SharedDisk, password As String, letter As String, serverRunning As Boolean,
                                               Optional forgetPassword As Action = Nothing) As Task(Of SharedDisk)
        Dim opened As SharedDisk
        Try
            opened = Await DiskOperations.OpenAsync(disk, password, serverRunning)
        Finally
            forgetPassword?.Invoke()
        End Try
        If Not String.IsNullOrEmpty(letter) Then DiskDriveLetters.Attach(opened, letter)
        Return opened
    End Function

End Class
