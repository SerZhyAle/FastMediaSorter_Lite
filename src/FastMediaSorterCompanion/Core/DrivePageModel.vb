Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' N-14 (ticket FMSWIN-0402 part 13-C2): the state of the Google Drive page without a control (structure/sm-account.md
''' 5.2-5.4) - which rows the queue shows, whether they changed since the list was drawn, whether a delete runs, and the words a
''' delete ends with. The old settings partial and the page of 13-J1 both draw from this class; it owns no control and starts
''' nothing: the host is only read, the network is touched by a delete the user confirmed.
'''
''' Rules it keeps from the partial it left:
'''   * the queue shows rows only while signed in or while Drive is unavailable to a signed-in PC; any other state shows none;
'''   * the list is rebuilt only when its rows changed (their keys, in order), so a selection survives the polling rounds;
'''   * one delete at a time: the flag is set before the first await, so a caller can turn the command off at once;
'''   * a cancelled delete (the window closed under it) is the caller's to end quietly: the cancellation reaches it.
''' </summary>
''' <summary>Fixture readings for <see cref="DrivePageModel"/> when no live <see cref="DriveChannelHost"/> may be built.</summary>
Friend NotInheritable Class DriveFixtureSnapshot
    Friend Property IsConfigured As Boolean = True
    Friend Property State As DriveChannelState = DriveChannelState.SignedOut
    Friend Property LastFailure As ExchangeDriveFailure = ExchangeDriveFailure.None
    Friend Property HasReachedDrive As Boolean
    Friend Property ResultText As String = ""
    Friend Property DeviceName As String = ""
    Friend Property DeviceId As String = ""
    Friend Property QueueView As DriveQueueView
    Friend Property ListedDevices As IReadOnlyList(Of ExchangeDeviceRecord)
End Class

Friend NotInheritable Class DrivePageModel

    Private ReadOnly _host As Func(Of DriveChannelHost)
    Private ReadOnly _fixture As DriveFixtureSnapshot
    Private _deleting As Boolean

    ''' <param name="host">The process's host (<see cref="DriveChannelHosts.Current"/>) unless a test hands in its own. Called only
    ''' when a member needs the host, never by the constructor, so building the model creates no host.</param>
    Friend Sub New(host As Func(Of DriveChannelHost))
        If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
        _host = host
    End Sub

    Private Sub New(fixture As DriveFixtureSnapshot)
        _fixture = fixture
    End Sub

    Friend Shared Function ForFixture(snapshot As DriveFixtureSnapshot) As DrivePageModel
        Return New DrivePageModel(If(snapshot, New DriveFixtureSnapshot()))
    End Function

    ''' <summary>Calls <paramref name="changed"/> whenever the process's Drive host reports a change, on the host's thread.
    ''' Subscribing creates no host and starts nothing (<see cref="DriveChannelHosts.SubscribeChanged"/>); disposing the answer ends
    ''' the calls.</summary>
    Friend Function Subscribe(changed As Action) As IDisposable
        If changed Is Nothing Then Throw New ArgumentNullException(NameOf(changed))
        If _fixture IsNot Nothing Then Return NoopSubscription.Instance
        Return DriveChannelHosts.SubscribeChanged(Sub(sender As Object, e As EventArgs) changed.Invoke())
    End Function

    ''' <summary>The rows the queue shows now, from the host's last round.</summary>
    Friend Function QueueRows() As IReadOnlyList(Of DriveQueueRow)
        If _fixture IsNot Nothing Then Return RowsOf(_fixture.State, _fixture.QueueView)
        Dim host As DriveChannelHost = _host()
        Return RowsOf(host.State, host.QueueView)
    End Function

    ''' <summary>The rows a view shows in a state: none unless signed in or unavailable to a signed-in PC, none without a view.
    ''' The partial passes the state it read once for the whole redraw.</summary>
    Friend Shared Function RowsOf(state As DriveChannelState, view As DriveQueueView) As IReadOnlyList(Of DriveQueueRow)
        Dim signedIn As Boolean = state = DriveChannelState.SignedIn OrElse state = DriveChannelState.Unavailable
        Return If(view Is Nothing OrElse Not signedIn, Array.Empty(Of DriveQueueRow)(), view.Rows)
    End Function

    ''' <summary>The keys of the rows, in their order: what the list compares to leave an unchanged list and its selection alone.</summary>
    Friend Shared Function KeysOf(rows As IReadOnlyList(Of DriveQueueRow)) As IReadOnlyList(Of String)
        If rows Is Nothing OrElse rows.Count = 0 Then Return Array.Empty(Of String)()
        Dim keys(rows.Count - 1) As String
        For i As Integer = 0 To rows.Count - 1
            keys(i) = rows(i).Key
        Next
        Return keys
    End Function

    ''' <summary>Whether two key lists name the same rows in the same order (ordinal). Nothing counts as no rows.</summary>
    Friend Shared Function SameKeys(a As IReadOnlyList(Of String), b As IReadOnlyList(Of String)) As Boolean
        Dim countA As Integer = If(a Is Nothing, 0, a.Count)
        Dim countB As Integer = If(b Is Nothing, 0, b.Count)
        If countA <> countB Then Return False
        For i As Integer = 0 To countA - 1
            If Not String.Equals(a(i), b(i), StringComparison.Ordinal) Then Return False
        Next
        Return True
    End Function

    ''' <summary>Whether the rows shown now differ from the keys the list was drawn with.</summary>
    Friend Function QueueKeysChanged(previous As IReadOnlyList(Of String)) As Boolean
        Return Not SameKeys(KeysOf(QueueRows()), previous)
    End Function

    ''' <summary>True while a delete runs: the delete command is off meanwhile.</summary>
    Friend ReadOnly Property Deleting As Boolean
        Get
            Return _deleting
        End Get
    End Property

    ''' <summary>Deletes the packet of <paramref name="row"/> from Drive, after the user's yes. Nothing when it was deleted (and when
    ''' a delete already runs - the caller checks <see cref="Deleting"/> first, so that answer never reaches it); else the sentence
    ''' of <see cref="DriveChannelText.QueueDeleteFailed"/>. A cancellation reaches the caller as it did.</summary>
    Friend Async Function DeleteAsync(row As DriveQueueRow, ct As CancellationToken) As Task(Of String)
        If row Is Nothing Then Throw New ArgumentNullException(NameOf(row))
        If _deleting Then Return Nothing
        If _fixture IsNot Nothing Then Return Nothing
        _deleting = True
        Try
            Dim failure As ExchangeDriveFailure = Await _host().DeleteQueuedPacketAsync(row.Packet, ct)
            Dim text As String = DriveChannelText.QueueDeleteFailed(failure)
            Return If(String.IsNullOrEmpty(text), Nothing, text)
        Finally
            _deleting = False
        End Try
    End Function

    ''' <summary>Tells the host whether the queue screen is open, so its poller keeps the queue's faster rhythm (item CQ).</summary>
    Friend Sub SetActive(active As Boolean)
        If _fixture IsNot Nothing Then Return
        _host().SetActive(active)
    End Sub

    Friend ReadOnly Property State As DriveChannelState
        Get
            Return If(_fixture IsNot Nothing, _fixture.State, _host().State)
        End Get
    End Property

    Friend ReadOnly Property IsConfigured As Boolean
        Get
            Return If(_fixture IsNot Nothing, _fixture.IsConfigured, _host().IsConfigured)
        End Get
    End Property

    Friend ReadOnly Property LastFailure As ExchangeDriveFailure
        Get
            Return If(_fixture IsNot Nothing, _fixture.LastFailure, _host().LastFailure)
        End Get
    End Property

    Friend ReadOnly Property HasReachedDrive As Boolean
        Get
            Return If(_fixture IsNot Nothing, _fixture.HasReachedDrive, _host().HasReachedDrive)
        End Get
    End Property

    Friend ReadOnly Property DeviceName As String
        Get
            Return If(_fixture IsNot Nothing, _fixture.DeviceName, _host().DeviceName)
        End Get
    End Property

    Friend ReadOnly Property DeviceId As String
        Get
            Return If(_fixture IsNot Nothing, _fixture.DeviceId, _host().DeviceId)
        End Get
    End Property

    Friend ReadOnly Property QueueView As DriveQueueView
        Get
            Return If(_fixture IsNot Nothing, _fixture.QueueView, _host().QueueView)
        End Get
    End Property

    ''' <summary>Maps a Drive packet sender/target device id to its item CX program display name (DEVICE-EXCHANGE item JA, DN-3).</summary>
    Friend Function ProgramForDevice(deviceId As String) As String
        If String.IsNullOrEmpty(deviceId) Then Return String.Empty
        If String.Equals(deviceId, DeviceId, StringComparison.Ordinal) Then
            Return ExternalControlWords.ProgramDisplayName("fms-windows")
        End If
        Dim devices As IReadOnlyList(Of ExchangeDeviceRecord) = If(_fixture IsNot Nothing,
                                                                   _fixture.ListedDevices,
                                                                   _host().ListedDirectory?.Devices)
        If devices Is Nothing Then Return String.Empty
        For Each d As ExchangeDeviceRecord In devices
            If d IsNot Nothing AndAlso String.Equals(d.DeviceId, deviceId, StringComparison.Ordinal) Then
                Return ExternalControlWords.ProgramDisplayName(d.Product)
            End If
        Next
        Return String.Empty
    End Function

    Friend Function ResultText() As String
        If _fixture IsNot Nothing Then Return If(_fixture.ResultText, "")
        Dim host As DriveChannelHost = _host()
        Return DriveChannelText.Result(host, host.State)
    End Function

    Friend Function SignInAsync() As Task
        If _fixture IsNot Nothing Then Return Task.CompletedTask
        Return _host().SignInAsync()
    End Function

    Friend Function SignOutAsync() As Task
        If _fixture IsNot Nothing Then Return Task.CompletedTask
        Return _host().SignOutAsync()
    End Function

    Friend Sub CancelSignIn()
        If _fixture IsNot Nothing Then Return
        _host().CancelSignIn()
    End Sub

    Private NotInheritable Class NoopSubscription
        Implements IDisposable
        Friend Shared ReadOnly Instance As New NoopSubscription()
        Public Sub Dispose() Implements IDisposable.Dispose
        End Sub
    End Class

End Class
