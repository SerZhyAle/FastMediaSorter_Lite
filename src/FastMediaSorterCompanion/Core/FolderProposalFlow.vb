Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Threading.Tasks

''' <summary>
''' Puts the folders other programs asked this one to share to the person, one at a time (ticket FMSWIN-0400, slice
''' 11-B3): the walk of <see cref="FolderProposalQueue"/> and its checks, with the question left to the caller. A
''' request stays a PROPOSAL until it is answered (108 H01): a folder that does not exist is dropped, nothing is asked
''' while sharing is unavailable here, and only a yes adds the folder.
''' </summary>
Friend NotInheritable Class FolderProposalFlow
    Private ReadOnly _queue As FolderProposalQueue
    Private ReadOnly _alive As Func(Of Boolean)
    Private ReadOnly _unavailable As Action
    Private ReadOnly _accepted As Func(Of String, Task)
    Private ReadOnly _sharingAvailable As Func(Of Boolean)
    Private ReadOnly _folderExists As Func(Of String, Boolean)

    ''' <param name="queue">The proposals the receiver staged.</param>
    ''' <param name="alive">False once the host is gone: nothing more is asked or added.</param>
    ''' <param name="unavailable">What the host does with a proposal it cannot serve here (the tray shows its window,
    ''' which explains why); nothing is queued.</param>
    ''' <param name="accepted">What a yes does. Nothing = <see cref="FolderCommands.AddFromProposalAsync"/> with no
    ''' window, the access questions answered No.</param>
    ''' <param name="sharingAvailable">Nothing = <see cref="ServerFeatures.IsEnabled"/> and
    ''' <see cref="WorkerProcess.IsAvailable"/>.</param>
    ''' <param name="folderExists">Nothing = <see cref="Directory.Exists"/>, a failed check read as "does not exist".</param>
    Friend Sub New(queue As FolderProposalQueue, alive As Func(Of Boolean), unavailable As Action,
                   Optional accepted As Func(Of String, Task) = Nothing,
                   Optional sharingAvailable As Func(Of Boolean) = Nothing,
                   Optional folderExists As Func(Of String, Boolean) = Nothing)
        If alive Is Nothing Then alive = Function() True
        If accepted Is Nothing Then accepted = AddressOf AddWithoutWindowAsync
        If sharingAvailable Is Nothing Then sharingAvailable = AddressOf CanShareHere
        If folderExists Is Nothing Then folderExists = AddressOf ExistsOnDisk
        _queue = queue
        _alive = alive
        _unavailable = unavailable
        _accepted = accepted
        _sharingAvailable = sharingAvailable
        _folderExists = folderExists
    End Sub

    ''' <summary>Walks the queue until it is empty. Every folder taken is completed, so the queue's retry window starts
    ''' after the answer. Never throws: a failure is logged and ends the walk.</summary>
    ''' <param name="ask">The question for one folder; True = the person said yes.</param>
    Friend Function NextAsync(ask As Func(Of String, Task(Of Boolean))) As Task
        Return NextAsync(Function(folder, fromViewer) ask.Invoke(folder))
    End Function

    ''' <summary>Walks the queue until it is empty, passing each proposal's origin to <paramref name="ask"/>.</summary>
    Friend Async Function NextAsync(ask As Func(Of String, Boolean, Task(Of Boolean))) As Task
        Try
            ' Posted, so the wake handler has already returned its acknowledgement and no question runs inside WndProc.
            Await Task.Yield()
            Dim proposal As FolderProposal = _queue.TakeNextProposal()
            While proposal.Folder.Length > 0 AndAlso _alive.Invoke()
                Try
                    Await PutAsync(proposal.Folder, proposal.FromViewer, ask)
                Finally
                    _queue.Complete(proposal.Folder)
                End Try
                proposal = _queue.TakeNextProposal()
            End While
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager: putting a folder request to the user", ex)
        End Try
    End Function

    ''' <summary>One proposal: the checks, then the question, then the add.</summary>
    Private Async Function PutAsync(folder As String, fromViewer As Boolean, ask As Func(Of String, Boolean, Task(Of Boolean))) As Task
        ' The existence check can block on a share that stopped answering: never on the UI thread.
        Dim exists As Boolean = Await Task.Run(Function() _folderExists.Invoke(folder))
        If Not _alive.Invoke() Then Return
        If Not exists Then
            AppFileLogger.WriteLine("Share Manager: a requested folder does not exist - dropped")
            Return
        End If
        If Not _sharingAvailable.Invoke() Then
            ' Sharing is not available here; the host explains that. Nothing is queued.
            If _unavailable IsNot Nothing Then _unavailable.Invoke()
            Return
        End If
        Dim yes As Boolean = Await ask.Invoke(folder, fromViewer)
        If Not yes OrElse Not _alive.Invoke() Then Return
        Await _accepted.Invoke(folder)
    End Function

    ''' <summary>The add with no window to ask from: the program's folder commands, the access questions answered No
    ''' (the grant can still be given later from the folder list).</summary>
    Private Shared Async Function AddWithoutWindowAsync(folder As String) As Task
        Dim commands As New FolderCommands(Function(q As FolderAccessQuestion) Task.FromResult(False))
        Await commands.AddFromProposalAsync(folder)
    End Function

    Private Shared Function CanShareHere() As Boolean
        Return ServerFeatures.IsEnabled() AndAlso WorkerProcess.IsAvailable()
    End Function

    Private Shared Function ExistsOnDisk(folder As String) As Boolean
        Try
            Return Directory.Exists(folder)
        Catch
            Return False
        End Try
    End Function
End Class
