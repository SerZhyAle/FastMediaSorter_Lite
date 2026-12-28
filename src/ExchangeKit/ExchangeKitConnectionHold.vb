Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-1284: additive public session-hold API for package hosts that need to stay Online on the exchange server
' and receive FilesArriving / ConnectionStateChanged without enabling command-v1 or publishing a folder.

''' <summary>A live hold on one signed-in entry's shared control stream. Dispose or call <see cref="StopAsync"/>
''' to release the hold; the stream closes with <c>bye</c> when no other lease remains.</summary>
Public NotInheritable Class ExchangeKitConnectionHold
    Implements IDisposable, IAsyncDisposable

    Private ReadOnly _client As ExchangeKitClient
    Private ReadOnly _entryId As String
    Private ReadOnly _held As ExchangeKitClient.SessionUse
    Private ReadOnly _closeGate As New Object()
    Private _closeTask As Task
    Private _released As Integer

    Friend Sub New(client As ExchangeKitClient, entryId As String, held As ExchangeKitClient.SessionUse)
        _client = client
        _entryId = If(entryId, "")
        _held = held
    End Sub

    Public ReadOnly Property EntryId As String
        Get
            Return _entryId
        End Get
    End Property

    ''' <summary>True until <see cref="StopAsync"/>, <see cref="DisposeAsync"/>, or <see cref="Dispose"/> begins releasing this hold.</summary>
    Public ReadOnly Property IsHeld As Boolean
        Get
            Return Volatile.Read(_released) = 0
        End Get
    End Property

    ''' <summary>Releases this connection hold and waits for the release to complete (including <c>bye</c> if this was the last lease).
    ''' Idempotent.</summary>
    Public Async Function StopAsync(Optional ct As CancellationToken = Nothing) As Task
        Dim closing As Task = BeginRelease()
        If ct.CanBeCanceled Then
            Await closing.WaitAsync(ct).ConfigureAwait(False)
        Else
            Await closing.ConfigureAwait(False)
        End If
    End Function

    ''' <summary>Releases this connection hold asynchronously. Idempotent.</summary>
    Public Function DisposeAsync() As ValueTask Implements IAsyncDisposable.DisposeAsync
        Return New ValueTask(BeginRelease())
    End Function

    ''' <summary>Releases this connection hold and waits for shutdown if this was the last session user. Idempotent.</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        BeginRelease().GetAwaiter().GetResult()
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeKitConnectionHold " & If(IsHeld, "Held", "Released")
    End Function

    Friend Function CloseAsync() As Task
        Return BeginRelease()
    End Function

    Private Function BeginRelease() As Task
        Dim tcs As TaskCompletionSource
        SyncLock _closeGate
            If _closeTask IsNot Nothing Then Return _closeTask
            Interlocked.Exchange(_released, 1)
            tcs = New TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
            _closeTask = tcs.Task
        End SyncLock
        Dim unused As Task = RunReleaseAsync(tcs)
        Return tcs.Task
    End Function

    Private Async Function RunReleaseAsync(tcs As TaskCompletionSource) As Task
        Try
            _client.UntrackConnectionHold(Me)
            Await _held.CloseAsync().ConfigureAwait(False)
            tcs.TrySetResult()
        Catch ex As Exception
            tcs.TrySetException(ex)
        End Try
    End Function

End Class

Partial Public NotInheritable Class ExchangeKitClient

    Private ReadOnly _connectionHolds As New Dictionary(Of String, List(Of ExchangeKitConnectionHold))(StringComparer.Ordinal)

    ''' <summary>Acquires a shared session lease for <paramref name="entryId"/> so the control stream stays <c>Online</c>
    ''' and surfaces <see cref="FilesArriving"/> and <see cref="ConnectionStateChanged"/> without declaring <c>command-v1</c>
    ''' or publishing a folder. Concurrent calls share this stream; disposing the returned hold releases the lease and closes
    ''' the stream with <c>bye</c> when no other lease remains.</summary>
    Public Async Function HoldConnectionAsync(entryId As String,
                                              Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitConnectionHold)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        ct.ThrowIfCancellationRequested()
        Dim held As SessionUse = Await AcquireAsync(entry, ct).ConfigureAwait(False)
        Dim hold As New ExchangeKitConnectionHold(Me, entry.Id, held)
        SyncLock _sessionGate
            Dim list As List(Of ExchangeKitConnectionHold) = Nothing
            If Not _connectionHolds.TryGetValue(entry.Id, list) Then
                list = New List(Of ExchangeKitConnectionHold)()
                _connectionHolds(entry.Id) = list
            End If
            list.Add(hold)
        End SyncLock
        Return hold
    End Function

    Friend Sub UntrackConnectionHold(hold As ExchangeKitConnectionHold)
        If hold Is Nothing Then Return
        SyncLock _sessionGate
            Dim list As List(Of ExchangeKitConnectionHold) = Nothing
            If _connectionHolds.TryGetValue(hold.EntryId, list) Then
                list.Remove(hold)
                If list.Count = 0 Then _connectionHolds.Remove(hold.EntryId)
            End If
        End SyncLock
    End Sub

    Friend Async Function ReleaseConnectionHoldsAsync(entryId As String) As Task
        If String.IsNullOrEmpty(entryId) Then Return
        Dim toRelease As List(Of ExchangeKitConnectionHold) = Nothing
        SyncLock _sessionGate
            Dim list As List(Of ExchangeKitConnectionHold) = Nothing
            If _connectionHolds.TryGetValue(entryId, list) Then
                toRelease = New List(Of ExchangeKitConnectionHold)(list)
                _connectionHolds.Remove(entryId)
            End If
        End SyncLock
        If toRelease Is Nothing Then Return
        For Each hold As ExchangeKitConnectionHold In toRelease
            Await hold.CloseAsync().ConfigureAwait(False)
        Next
    End Function

End Class
