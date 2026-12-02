Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The shared-disk list and what its page knows about it (ticket FMSWIN-0400, slice 11-G1). No window type:
''' the old disks window and the kit page both read it.</summary>
Friend NotInheritable Class DiskListSource

    Private ReadOnly _send As Func(Of Task(Of WorkerResponse))
    Private ReadOnly _reconcile As Action(Of IEnumerable(Of SharedDisk))
    Private ReadOnly _probeMount As Func(Of String, Boolean)
    Private _rows As IReadOnlyList(Of SharedDisk) = Array.Empty(Of SharedDisk)()
    Private _availableMounts As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    Friend Sub New()
        Me.New(AddressOf SendListRequest, AddressOf DiskDriveLetters.Reconcile, AddressOf DirectoryExistsSafe)
    End Sub

    ''' <summary>Fake worker answers must be kept away from the real session's drive aliases, so both are given.</summary>
    Friend Sub New(send As Func(Of Task(Of WorkerResponse)), reconcile As Action(Of IEnumerable(Of SharedDisk)),
                   Optional probeMount As Func(Of String, Boolean) = Nothing)
        _send = send
        _reconcile = reconcile
        _probeMount = If(probeMount, Function(path As String) Not String.IsNullOrEmpty(path))
    End Sub

    ''' <summary>The records of the last accepted answer, in the worker's order (empty before the first one).</summary>
    Friend ReadOnly Property Rows As IReadOnlyList(Of SharedDisk)
        Get
            Return _rows
        End Get
    End Property

    ''' <summary>How many of <see cref="Rows"/> say exactly "open"; an unknown state is never counted.</summary>
    Friend ReadOnly Property OpenCount As Integer
        Get
            Return _rows.Where(Function(d) d.State = "open").Count()
        End Get
    End Property

    ''' <summary>The failure text of the last disk command, empty when it succeeded. The command runner owns it:
    ''' a list read neither sets nor clears it, so the reload after a command keeps the command's failure.</summary>
    Friend Property LastFailure As String = ""

    ''' <summary>True while a disk command runs. The command runner owns it.</summary>
    Friend Property IsBusy As Boolean

    ''' <summary>The row with this container id, Nothing when the list has none.</summary>
    Friend Function Row(key As String) As SharedDisk
        Return _rows.FirstOrDefault(Function(d) d.ContainerId = key)
    End Function

    ''' <summary>Cached off-thread check of whether the row's mount path existed at the last load (no I/O on read).</summary>
    Friend Function MountExists(key As String) As Boolean
        Dim d As SharedDisk = Row(key)
        If d Is Nothing OrElse String.IsNullOrEmpty(d.MountPath) Then Return False
        Return _availableMounts.Contains(d.MountPath)
    End Function

    ''' <summary>One whole read: ask the worker, check the answer, keep the rows and reconcile the drive letters.
    ''' THIS READ WRITES: the drive-letter records of this session are reconciled with the answer. A cancelled read
    ''' asks nothing, or drops the answer before anything is kept or written.</summary>
    Friend Async Function Load(ct As CancellationToken) As Task(Of IReadOnlyList(Of SharedDisk))
        ct.ThrowIfCancellationRequested()
        Dim response As WorkerResponse = Await RequestAsync()
        ct.ThrowIfCancellationRequested()
        Dim disks As List(Of SharedDisk) = ListOf(response)
        Accept(disks)
        _availableMounts = Await Task.Run(Function() ProbeMounts(disks), ct)
        Return _rows
    End Function

    ''' <summary>Seeds rows and mount availability without contacting a worker (for fixtures).</summary>
    Friend Sub Seed(disks As IEnumerable(Of SharedDisk))
        Dim list As List(Of SharedDisk) = If(disks Is Nothing, New List(Of SharedDisk)(), disks.ToList())
        _rows = list
        _availableMounts = ProbeMounts(list)
    End Sub

    Private Function ProbeMounts(disks As IEnumerable(Of SharedDisk)) As HashSet(Of String)
        Dim found As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If disks Is Nothing Then Return found
        For Each d As SharedDisk In disks
            If d IsNot Nothing AndAlso Not String.IsNullOrEmpty(d.MountPath) AndAlso _probeMount(d.MountPath) Then
                found.Add(d.MountPath)
            End If
        Next
        Return found
    End Function

    Private Shared Function DirectoryExistsSafe(path As String) As Boolean
        Try
            Return Not String.IsNullOrEmpty(path) AndAlso IO.Directory.Exists(path)
        Catch
            Return False
        End Try
    End Function

    ''' <summary>The three steps of <see cref="Load"/>, apart for the old window, which draws the rows before the
    ''' drive letters are reconciled and drops an answer that arrives after it was closed.</summary>
    Friend Function RequestAsync() As Task(Of WorkerResponse)
        Return _send()
    End Function

    ''' <summary>The records of an answer. A refused answer throws the worker's refusal; an answer with no list to
    ''' read throws <see cref="DiskListException"/>.</summary>
    Friend Shared Function ListOf(response As WorkerResponse) As List(Of SharedDisk)
        DiskSharing.RequireSuccess(response)
        ' An absent "disks" on an ok schema-2 answer is an empty list (the worker omits it when
        ' nothing is shared); only an answer that is not ok at all has no list to show.
        Dim disks As List(Of SharedDisk) = DiskSharing.DisksOf(response)
        If disks Is Nothing Then Throw New DiskListException()
        Return disks
    End Function

    ''' <summary>Keeps the rows, then writes the drive-letter records (<see cref="DiskDriveLetters.Reconcile"/>).
    ''' The rows are live state, so they stay even when the reconcile fails.</summary>
    Friend Sub Accept(disks As List(Of SharedDisk))
        _rows = disks
        _reconcile(disks)
    End Sub

    Private Shared Function SendListRequest() As Task(Of WorkerResponse)
        Return DiskSharing.SendAsync(New WorkerRequest With {.type = "disk-list"})
    End Function

End Class

''' <summary>An answer to "disk-list" that holds no list. Its text is never shown: the old window words it as any
''' other failure (<see cref="DiskSharing.FailureText"/>), the page shows its failed state.</summary>
Friend NotInheritable Class DiskListException
    Inherits Exception

    Friend Sub New()
        MyBase.New("Missing disk list.")
    End Sub
End Class
