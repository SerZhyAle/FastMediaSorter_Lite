Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Globalization

''' <summary>What changed in the process-wide on-air state (FMSWIN-0393 stage 16-A1c).</summary>
Friend Enum LiveOnAirChange
    Started = 0
    Stopped = 1
    SourceEnded = 2
    ListenersChanged = 3
End Enum

''' <summary>One process-wide live on-air state read by the live page, the tree badge, the chip and (through
''' <see cref="LiveBroadcastHost.StateChanged"/>) the shell snapshot service (FMSWIN-0393 stage 16-A1c,
''' structure/sm-broadcasts.md 10.3). Touches no UI thread and raises <see cref="Changed"/> on the caller's thread.</summary>
Friend NotInheritable Class LiveOnAirState

    Private Shared ReadOnly _current As New LiveOnAirState()

    Friend Shared ReadOnly Property Current As LiveOnAirState
        Get
            Return _current
        End Get
    End Property

    ''' <summary>A fresh instance for facts or isolated fixtures; never the process singleton.</summary>
    Friend Shared Function ForTest() As LiveOnAirState
        Return New LiveOnAirState()
    End Function

    Private ReadOnly _gate As New Object()
    Private _isOnAir As Boolean
    Private _sourceName As String = ""
    Private _startedAtUtc As Date = Date.MinValue
    Private _listeners As Integer
    Private _relayListeners As Integer?
    Private _attached As Boolean
    Private _controller As LiveBroadcastController

    Private Sub New()
    End Sub

    Friend ReadOnly Property IsOnAir As Boolean
        Get
            SyncLock _gate
                Return _isOnAir
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property SourceName As String
        Get
            SyncLock _gate
                Return _sourceName
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property StartedAtUtc As Date
        Get
            SyncLock _gate
                Return _startedAtUtc
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property Listeners As Integer
        Get
            SyncLock _gate
                Return _listeners
            End SyncLock
        End Get
    End Property

    ''' <summary>Active relay listener count reported by `broadcast-listeners` (DEVICE-EXCHANGE 1.58 item KA), or Nothing when none is held.</summary>
    Friend ReadOnly Property RelayListeners As Integer?
        Get
            SyncLock _gate
                Return _relayListeners
            End SyncLock
        End Get
    End Property

    ''' <summary>Combined direct/tunnel listeners and, when known, relay listeners.</summary>
    Friend ReadOnly Property TotalListeners As Integer
        Get
            SyncLock _gate
                Return _listeners + If(_relayListeners.HasValue, _relayListeners.Value, 0)
            End SyncLock
        End Get
    End Property

    Friend Sub SetRelayListeners(count As Integer?)
        Dim normalized As Integer? = If(count.HasValue AndAlso count.Value >= 0, count, CType(Nothing, Integer?))
        SyncLock _gate
            If Not _isOnAir Then Return
            If _relayListeners.HasValue = normalized.HasValue AndAlso
               (Not _relayListeners.HasValue OrElse _relayListeners.Value = normalized.Value) Then Return
            _relayListeners = normalized
        End SyncLock
        RaiseEvent Changed(LiveOnAirChange.ListenersChanged)
    End Sub

    ''' <summary>The floating chip handle lives here so page close and re-open never duplicate it (structure 5.3).</summary>
    Friend Property ChipHandle As IDisposable

    Friend Event Changed As Action(Of LiveOnAirChange)

    Friend Function ChipText(nowUtc As Date) As String
        Dim onAir As Boolean
        Dim started As Date
        SyncLock _gate
            onAir = _isOnAir
            started = _startedAtUtc
        End SyncLock
        Dim elapsed As TimeSpan = If(onAir AndAlso started > Date.MinValue, nowUtc - started, TimeSpan.Zero)
        Return Localization.TF("В ЭФИРЕ {0}", ElapsedText(elapsed))
    End Function

    Friend Shared Function ElapsedText(span As TimeSpan) As String
        If span < TimeSpan.Zero Then span = TimeSpan.Zero
        Dim totalHours As Integer = CInt(Math.Floor(span.TotalHours))
        Return String.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", totalHours, span.Minutes, span.Seconds)
    End Function

    ''' <summary>Test and fixture seam: sets the four values and raises <see cref="Changed"/> without touching any
    ''' controller. Never called from shipped production paths.</summary>
    Friend Sub SetForTest(isOnAir As Boolean, sourceName As String, startedAtUtc As Date, listeners As Integer,
                          Optional relayListeners As Integer? = Nothing)
        Dim nextName As String = If(sourceName, "")
        Dim nextListeners As Integer = Math.Max(0, listeners)
        Dim nextRelay As Integer? = If(relayListeners.HasValue AndAlso relayListeners.Value >= 0, relayListeners, CType(Nothing, Integer?))
        Dim change As LiveOnAirChange
        SyncLock _gate
            Dim sameLive As Boolean = _isOnAir AndAlso isOnAir AndAlso
                                      String.Equals(_sourceName, nextName, StringComparison.Ordinal) AndAlso
                                      _startedAtUtc = startedAtUtc
            _isOnAir = isOnAir
            _sourceName = nextName
            _startedAtUtc = startedAtUtc
            _listeners = nextListeners
            _relayListeners = If(isOnAir, nextRelay, CType(Nothing, Integer?))
            If sameLive Then
                change = LiveOnAirChange.ListenersChanged
            Else
                change = If(isOnAir, LiveOnAirChange.Started, LiveOnAirChange.Stopped)
            End If
        End SyncLock
        RaiseEvent Changed(change)
    End Sub

    Friend Sub Attach()
        Dim ctrl As LiveBroadcastController = Nothing
        SyncLock _gate
            If _attached Then Return
            _attached = True
            Dim existing As LiveProducerState = LiveBroadcastHost.CurrentState()
            SyncFromStateLocked(existing)
            ctrl = LiveBroadcastHost.Controller()
            _controller = ctrl
        End SyncLock
        AddHandler Changed, AddressOf LiveBroadcastHost.ForwardOnAir
        AddHandler LiveBroadcastSession.Current.Changed, AddressOf OnSessionChanged
        AddHandler ctrl.ListenersChanged, AddressOf OnListenersChanged
        AddHandler ctrl.SourceEnded, AddressOf OnControllerSourceEnded
    End Sub

    Friend Sub Detach()
        Dim ctrl As LiveBroadcastController
        SyncLock _gate
            If Not _attached Then Return
            _attached = False
            ctrl = _controller
            _controller = Nothing
        End SyncLock
        RemoveHandler Changed, AddressOf LiveBroadcastHost.ForwardOnAir
        RemoveHandler LiveBroadcastSession.Current.Changed, AddressOf OnSessionChanged
        If ctrl IsNot Nothing Then
            RemoveHandler ctrl.ListenersChanged, AddressOf OnListenersChanged
            RemoveHandler ctrl.SourceEnded, AddressOf OnControllerSourceEnded
        End If
    End Sub

    Private Sub OnSessionChanged(change As LiveSessionChange)
        Select Case change
            Case LiveSessionChange.Started
                Dim st As LiveProducerState = LiveBroadcastHost.CurrentState()
                SyncLock _gate
                    SyncFromStateLocked(st)
                    _isOnAir = True
                    If _startedAtUtc = Date.MinValue Then _startedAtUtc = Date.UtcNow
                End SyncLock
                RaiseEvent Changed(LiveOnAirChange.Started)
            Case LiveSessionChange.Stopped
                SyncLock _gate
                    _isOnAir = False
                    _sourceName = ""
                    _startedAtUtc = Date.MinValue
                    _listeners = 0
                    _relayListeners = Nothing
                End SyncLock
                RaiseEvent Changed(LiveOnAirChange.Stopped)
            Case LiveSessionChange.SourceEnded
                SyncLock _gate
                    _isOnAir = False
                    _sourceName = ""
                    _startedAtUtc = Date.MinValue
                    _listeners = 0
                    _relayListeners = Nothing
                End SyncLock
                RaiseEvent Changed(LiveOnAirChange.SourceEnded)
        End Select
    End Sub

    Private Sub OnListenersChanged(sender As Object, e As EventArgs)
        Dim st As LiveProducerState = LiveBroadcastHost.CurrentState()
        Dim nextCount As Integer = If(st Is Nothing, 0, Math.Max(0, st.Listeners))
        SyncLock _gate
            If Not _isOnAir OrElse _listeners = nextCount Then Return
            _listeners = nextCount
        End SyncLock
        RaiseEvent Changed(LiveOnAirChange.ListenersChanged)
    End Sub

    Private Sub OnControllerSourceEnded(reason As String)
        If Not String.IsNullOrEmpty(LiveSessionState.Current.OnAirBroadcastId) Then
            LiveBroadcastSession.Current.SourceEnded(reason)
            Return
        End If
        Dim wasOnAir As Boolean
        SyncLock _gate
            wasOnAir = _isOnAir
            _isOnAir = False
            _sourceName = ""
            _startedAtUtc = Date.MinValue
            _listeners = 0
            _relayListeners = Nothing
        End SyncLock
        If wasOnAir Then RaiseEvent Changed(LiveOnAirChange.SourceEnded)
    End Sub

    Private Sub SyncFromStateLocked(state As LiveProducerState)
        If state IsNot Nothing AndAlso state.Running Then
            _isOnAir = True
            _sourceName = state.DisplayTitle()
            _startedAtUtc = state.StartedAtUtc
            _listeners = Math.Max(0, state.Listeners)
            Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
            _relayListeners = If(agent Is Nothing, CType(Nothing, Integer?), agent.RelayListenersFor(state.BroadcastId))
        Else
            _isOnAir = False
            _sourceName = ""
            _startedAtUtc = Date.MinValue
            _listeners = 0
            _relayListeners = Nothing
        End If
    End Sub

End Class
