Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' N-4 (ticket FMSWIN-0402 part 13-C1): the server clipboard block of the exchange account page without a control
''' (structure/sm-account.md 3.3) - whether the two transfer commands and the size refresh are free, the words of a running
''' transfer, the last result, and the measured size of the clipboard on the servers. The old settings partial and the page of
''' 13-H both draw from this class; it owns no control and no clipboard.
'''
''' Rules it keeps from the partial it left:
'''   * one transfer at a time is the coordinator's rule (<see cref="ClipboardCoordinator"/>); this class only asks it;
'''   * a size measurement reads the servers' metadata only (<see cref="ClipboardExchange.QueryClipboardSizeAsync"/>), never the
'''     clipboard, and runs only while no transfer and no other measurement runs;
'''   * a finished transfer makes the measured size unknown again, and a measurement still being read when a transfer finishes is
'''     dropped when it returns (<see cref="StaleGuard"/>): an old size never looks current after a transfer;
'''   * the coordinator's events reach a subscriber on the thread that started the operation, as they always did.
''' </summary>
Friend NotInheritable Class ClipboardPageModel
    Implements IDisposable

    Private ReadOnly _coordinator As ClipboardCoordinator
    ''' <summary>Not read-only: ClipboardSlotStatusTests puts its own reader into a built settings window, as it did with the
    ''' window's field before N-4.</summary>
    Private _exchange As ClipboardExchange
    Private ReadOnly _sizeGuard As StaleGuard
    Private ReadOnly _lifetime As New CancellationTokenSource()
    Private ReadOnly _changed As New List(Of Action)()
    Private ReadOnly _gate As New Object()
    Private _queryRunning As Boolean
    Private _disposed As Boolean
    Private _lastResult As ClipboardFinishedEventArgs
    Private _sizeText As String = UnknownSizeText()
    Private _measureFailure As String = ""
    Private _fixtureBusy As Boolean
    Private _fixtureProgress As String = ""

    ''' <param name="coordinator">The process-wide coordinator unless a test hands in its own.</param>
    ''' <param name="exchange">One metadata reader for this page unless a test hands in its own.</param>
    ''' <param name="sizeGuard">The guard the measurement takes its token from: a window that invalidates its loads when it closes
    ''' passes its own, so its release supersedes a measurement still being read. A new guard otherwise.</param>
    Friend Sub New(Optional coordinator As ClipboardCoordinator = Nothing, Optional exchange As ClipboardExchange = Nothing,
                   Optional sizeGuard As StaleGuard = Nothing)
        _coordinator = If(coordinator, ClipboardCoordinator.Current)
        _exchange = If(exchange, New ClipboardExchange())
        _sizeGuard = If(sizeGuard, New StaleGuard())
        AddHandler _coordinator.StateChanged, AddressOf OnStateChanged
        AddHandler _coordinator.Finished, AddressOf OnFinished
    End Sub

    ''' <summary>The words of a size that has not been measured since the last transfer.</summary>
    Friend Shared Function UnknownSizeText() As String
        Return Localization.T("Размер буфера неизвестен. Нажмите «Обновить».")
    End Function

    ''' <summary>Calls <paramref name="changed"/> after every state change of the coordinator (a transfer began, moved or ended) and
    ''' after every finished transfer, once this class has taken the result in. Disposing the answer ends the calls.</summary>
    Friend Function Subscribe(changed As Action) As IDisposable
        If changed Is Nothing Then Throw New ArgumentNullException(NameOf(changed))
        SyncLock _gate
            _changed.Add(changed)
        End SyncLock
        Return New Subscription(Me, changed)
    End Function

    ''' <summary>True while a transfer or a size measurement runs: the two transfer commands and the refresh are off meanwhile.</summary>
    Friend Function IsBusy() As Boolean
        Return _fixtureBusy OrElse _queryRunning OrElse _coordinator.IsRunning
    End Function

    ''' <summary>Starts one send or one get through the coordinator. Its result arrives as <see cref="LastResult"/>.</summary>
    Friend Function RunAsync(isSend As Boolean) As Task
        Return _coordinator.RunAsync(isSend)
    End Function

    ''' <summary>"Sending the clipboard.. 42 %" while a transfer runs, else "".</summary>
    Friend ReadOnly Property ProgressText As String
        Get
            If _fixtureBusy Then Return _fixtureProgress
            If Not _coordinator.IsRunning Then Return ""
            Return _coordinator.ProgressText
        End Get
    End Property

    ''' <summary>Poses a fixture model without starting a transfer or contacting a server.</summary>
    Friend Sub SeedFixture(sizeText As String, progressText As String, busy As Boolean, lastResult As ClipboardFinishedEventArgs)
        _sizeText = If(sizeText, UnknownSizeText())
        _fixtureProgress = If(progressText, "")
        _fixtureBusy = busy
        _lastResult = lastResult
    End Sub

    ''' <summary>The last finished transfer (its paragraph and whether it succeeded); Nothing until the first one ends.</summary>
    Friend ReadOnly Property LastResult As ClipboardFinishedEventArgs
        Get
            Return _lastResult
        End Get
    End Property

    ''' <summary>The measured size of the clipboard on each server, one line per server; the unknown text until a measurement
    ''' returned and again after each finished transfer.</summary>
    Friend ReadOnly Property SizeText As String
        Get
            Return _sizeText
        End Get
    End Property

    ''' <summary>The sentence of a measurement that failed, "" otherwise; set by <see cref="MeasureAsync"/>.</summary>
    Friend ReadOnly Property MeasureFailure As String
        Get
            Return _measureFailure
        End Get
    End Property

    ''' <summary>Reads the size of the clipboard on every server of the account (metadata only). Does nothing while a transfer or
    ''' another measurement runs. A result that a finished transfer has made stale is dropped; a cancelled read ends quietly; any
    ''' other failure is the sentence of <see cref="MeasureFailure"/>. Never throws. The flag of <see cref="IsBusy"/> is set before
    ''' the first await, so a caller can draw the busy state at once.</summary>
    Friend Async Function MeasureAsync(ct As CancellationToken) As Task
        If _disposed OrElse IsBusy() Then Return
        _queryRunning = True
        _measureFailure = ""
        Dim token As Long = _sizeGuard.Begin()
        Try
            _sizeText = UnknownSizeText()
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, ct)
                Dim slots As IReadOnlyList(Of ClipboardSlotStatus) = Await _exchange.QueryClipboardSizeAsync(linked.Token)
                If _disposed Then Return
                If Not _sizeGuard.IsCurrent(token) Then Return   ' a transfer finished while the size was being read: it predates it
                Dim lines As New List(Of String)()
                For Each slot As ClipboardSlotStatus In slots
                    lines.Add(slot.DisplayText())
                Next
                If lines.Count = 0 Then
                    _sizeText = ClipboardMessages.TextOf(New ClipboardLine(ClipboardLineCode.NoServer))
                Else
                    lines.Add(Localization.TF("Измерено: {0}", DateTime.Now.ToString("t", Globalization.CultureInfo.CurrentCulture)))
                    _sizeText = String.Join(Environment.NewLine, lines)
                End If
            End Using
        Catch ex As OperationCanceledException
            ' Closing the page cancels the metadata sessions.
        Catch ex As ObjectDisposedException When _disposed
            ' The page went away between the check and the read.
        Catch ex As Exception
            _measureFailure = ClipboardMessages.TextOf(New ClipboardLine(ClipboardLineCode.ClipboardUnreadable))
        Finally
            _queryRunning = False
        End Try
    End Function

    Private Sub OnStateChanged(sender As Object, e As EventArgs)
        If _disposed Then Return
        RaiseChanged()
    End Sub

    Private Sub OnFinished(sender As Object, e As ClipboardFinishedEventArgs)
        If _disposed Then Return
        _lastResult = e
        ' The slot may have changed; an old measurement must never look current after a transfer - not even one that is still
        ' being read: its token goes stale here, so it is dropped when it returns.
        _sizeGuard.Invalidate()
        _sizeText = UnknownSizeText()
        RaiseChanged()
    End Sub

    Private Sub RaiseChanged()
        Dim listeners As Action()
        SyncLock _gate
            listeners = _changed.ToArray()
        End SyncLock
        For Each listener As Action In listeners
            listener.Invoke()
        Next
    End Sub

    Private Sub Unsubscribe(changed As Action)
        SyncLock _gate
            _changed.Remove(changed)
        End SyncLock
    End Sub

    ''' <summary>Cancels a measurement still being read and stops listening to the coordinator. Idempotent.</summary>
    Friend Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        _disposed = True
        RemoveHandler _coordinator.StateChanged, AddressOf OnStateChanged
        RemoveHandler _coordinator.Finished, AddressOf OnFinished
        SyncLock _gate
            _changed.Clear()
        End SyncLock
        _lifetime.Cancel()
        _lifetime.Dispose()
    End Sub

    Private NotInheritable Class Subscription
        Implements IDisposable

        Private _owner As ClipboardPageModel
        Private ReadOnly _changed As Action

        Friend Sub New(owner As ClipboardPageModel, changed As Action)
            _owner = owner
            _changed = changed
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Dim owner As ClipboardPageModel = Interlocked.Exchange(_owner, Nothing)
            If owner IsNot Nothing Then owner.Unsubscribe(_changed)
        End Sub
    End Class

End Class
