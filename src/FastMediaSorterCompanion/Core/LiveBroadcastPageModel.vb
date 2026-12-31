Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Threading

Friend Enum LiveServerTone
    Neutral = 0
    Listed = 1
    Failed = 2
End Enum

''' <summary>Every predicate, summary, state line and live subscription of the <c>live</c> page (FMSWIN-0393 stage
''' 16-A1c / 16-D2, structure/sm-broadcasts.md 2.2-2.7 and 10.3). Touches no UI type and reads no device.</summary>
Friend NotInheritable Class LiveBroadcastPageModel

    Private ReadOnly _session As LiveSessionState
    Private ReadOnly _onAir As LiveOnAirState
    Private ReadOnly _sources As LiveSourceCatalog
    Private ReadOnly _readState As Func(Of LiveProducerState)
    Private ReadOnly _readCanRotate As Func(Of Boolean)
    Private ReadOnly _readHasAgent As Func(Of Boolean)
    Private ReadOnly _readAccountBroadcasts As Func(Of IReadOnlyList(Of ExchangeBroadcastRecord))
    Private ReadOnly _clockUtc As Func(Of Date)
    Private ReadOnly _readServerStatus As Func(Of ExchangeDeviceStatus)
    Private ReadOnly _readServerAnswer As Func(Of String, (Listed As Boolean, Refusal As ExchangeRefusal?))

    Friend Sub New(session As LiveSessionState,
                   onAir As LiveOnAirState,
                   sources As LiveSourceCatalog,
                   Optional readState As Func(Of LiveProducerState) = Nothing,
                   Optional readCanRotate As Func(Of Boolean) = Nothing,
                   Optional readHasAgent As Func(Of Boolean) = Nothing,
                   Optional clockUtc As Func(Of Date) = Nothing,
                   Optional readAccountBroadcasts As Func(Of IReadOnlyList(Of ExchangeBroadcastRecord)) = Nothing,
                   Optional readServerStatus As Func(Of ExchangeDeviceStatus) = Nothing,
                   Optional readServerAnswer As Func(Of String, (Listed As Boolean, Refusal As ExchangeRefusal?)) = Nothing)
        If session Is Nothing Then Throw New ArgumentNullException(NameOf(session))
        If onAir Is Nothing Then Throw New ArgumentNullException(NameOf(onAir))
        If sources Is Nothing Then Throw New ArgumentNullException(NameOf(sources))
        _session = session
        _onAir = onAir
        _sources = sources
        _readState = If(readState, AddressOf LiveBroadcastHost.CurrentState)
        _readCanRotate = If(readCanRotate, AddressOf DefaultReadCanRotate)
        _readHasAgent = If(readHasAgent, Function() ExchangeDeviceHost.Current IsNot Nothing)
        _readAccountBroadcasts = If(readAccountBroadcasts, AddressOf DefaultReadAccountBroadcasts)
        _clockUtc = If(clockUtc, Function() Date.UtcNow)
        _readServerStatus = If(readServerStatus, Function() ExchangeDeviceHost.Current?.GetStatus())
        _readServerAnswer = If(readServerAnswer, AddressOf DefaultReadServerAnswer)
    End Sub

    Private Shared Function DefaultReadServerAnswer(broadcastId As String) As (Listed As Boolean, Refusal As ExchangeRefusal?)
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent Is Nothing Then Return (False, Nothing)
        Return agent.BroadcastServerAnswer(broadcastId)
    End Function

    Private Shared Function DefaultReadAccountBroadcasts() As IReadOnlyList(Of ExchangeBroadcastRecord)
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent Is Nothing Then Return Array.Empty(Of ExchangeBroadcastRecord)()
        Dim snapshot As ExchangeDirectorySnapshot = agent.GetFullDirectory()
        If snapshot Is Nothing OrElse snapshot.Broadcasts Is Nothing Then Return Array.Empty(Of ExchangeBroadcastRecord)()
        Return snapshot.Broadcasts
    End Function

    Private Shared Function DefaultReadCanRotate() As Boolean
        Dim st As LiveProducerState = LiveBroadcastHost.CurrentState()
        If st Is Nothing OrElse Not st.Running Then Return False
        Return LiveBroadcastHost.Controller().CanRotateLinkPassword
    End Function

    ''' <summary>False in fixtures and isolated tests so <see cref="Subscribe"/> does not attach to process-wide
    ''' singletons or start a background timer.</summary>
    Friend Property AttachLiveEvents As Boolean = True

    Friend ReadOnly Property Session As LiveSessionState
        Get
            Return _session
        End Get
    End Property

    Friend ReadOnly Property OnAirState As LiveOnAirState
        Get
            Return _onAir
        End Get
    End Property

    Friend ReadOnly Property Sources As LiveSourceCatalog
        Get
            Return _sources
        End Get
    End Property

    ' --- predicates (structure 2.2) ---

    Friend ReadOnly Property OnAir As Boolean
        Get
            If _onAir.IsOnAir Then Return True
            Dim st As LiveProducerState = _readState()
            Return st IsNot Nothing AndAlso st.Running
        End Get
    End Property

    Friend ReadOnly Property SourceChosen As Boolean
        Get
            Return _session.SourceChosen OrElse OnAir
        End Get
    End Property

    Friend ReadOnly Property Kind As LiveSessionKind
        Get
            Return _session.Kind
        End Get
    End Property

    Friend ReadOnly Property IsVideo As Boolean
        Get
            Return SourceChosen AndAlso (Kind = LiveSessionKind.Screen OrElse Kind = LiveSessionKind.Camera)
        End Get
    End Property

    Friend ReadOnly Property NoSound As Boolean
        Get
            Return IsVideo AndAlso _session.VideoAudio = LiveVideoAudioSource.None
        End Get
    End Property

    Friend ReadOnly Property HasAudio As Boolean
        Get
            Return SourceChosen AndAlso (Kind = LiveSessionKind.Microphone OrElse Kind = LiveSessionKind.SystemAudio OrElse (IsVideo AndAlso _session.VideoAudio <> LiveVideoAudioSource.None))
        End Get
    End Property

    Friend ReadOnly Property HasMicrophoneSound As Boolean
        Get
            Return SourceChosen AndAlso (Kind = LiveSessionKind.Microphone OrElse (IsVideo AndAlso _session.VideoAudio = LiveVideoAudioSource.Microphone))
        End Get
    End Property

    Friend ReadOnly Property UsesSystemAudio As Boolean
        Get
            Return SourceChosen AndAlso (Kind = LiveSessionKind.SystemAudio OrElse (IsVideo AndAlso _session.VideoAudio = LiveVideoAudioSource.SystemAudio))
        End Get
    End Property

    Friend ReadOnly Property HandOffReady As Boolean
        Get
            Return LiveStartRefusals.HandOffRefusal(_readState()).Length = 0
        End Get
    End Property

    Friend ReadOnly Property CanRotate As Boolean
        Get
            Return OnAir AndAlso _readCanRotate()
        End Get
    End Property

    Friend ReadOnly Property ExchangeAgent As Boolean
        Get
            Return _readHasAgent()
        End Get
    End Property

    Friend ReadOnly Property ShowOwnDevicesNotice As Boolean
        Get
            If Not ExchangeAgent Then Return False
            If OnAir AndAlso (Not String.IsNullOrEmpty(_session.ExchangeNote) OrElse ServerLine().Tone = LiveServerTone.Failed) Then Return False
            Return True
        End Get
    End Property

    Friend ReadOnly Property Casting As Boolean
        Get
            Return Not String.IsNullOrEmpty(_session.CastReceiverId)
        End Get
    End Property

    Friend ReadOnly Property HasAccountBroadcasts As Boolean
        Get
            If Not ExchangeAgent Then Return False
            Dim list As IReadOnlyList(Of ExchangeBroadcastRecord) = _readAccountBroadcasts()
            Return list IsNot Nothing AndAlso list.Count > 0
        End Get
    End Property

    Friend ReadOnly Property LastRefusal As String
        Get
            Return If(_session.LastRefusal, "")
        End Get
    End Property

    ''' <summary>Clears a remembered window once a screen snapshot confirms it is no longer open, so the stored
    ''' target matches the fallback "Нет, весь экран" shown by source_window (FMSWIN-1402).</summary>
    Friend Function ClearStaleWindow(Optional persist As Boolean = False) As Boolean
        If Not _sources.HasWindowsSnapshot Then Return False
        Dim title As String = _session.WindowTitle
        Dim proc As String = _session.WindowProcess
        If String.IsNullOrEmpty(title) AndAlso String.IsNullOrEmpty(proc) Then Return False
        If _sources.FindWindowId(title, proc).Length > 0 Then Return False
        If Not String.Equals(_session.WindowTitle, title, StringComparison.Ordinal) OrElse
           Not String.Equals(_session.WindowProcess, proc, StringComparison.Ordinal) Then Return False
        _session.ClearScreenWindow(persist)
        Return True
    End Function

    Friend Property DraftPending As Boolean
    Friend Property LevelPeak As Double

    ' --- texts (table 2.7 and 2.3) ---

    Friend Function OwnDevicesText() As String
        If OnAir Then
            Return Localization.T("Ваши устройства уже видят трансляцию: откройте на них StreamsPlayer или FMS")
        End If
        Return Localization.T("Ваши устройства увидят трансляцию сами: откройте на них StreamsPlayer или FMS.")
    End Function

    Friend Function AirStateText() As String
        If Casting Then Return Localization.TF("Воспроизводится на: {0}", _session.CastReceiverName)
        If OnAir Then
            Return Localization.TF("Идёт живая трансляция - {0}.", SourceDisplayName())
        End If
        If _session.IdleCause = LiveIdleCause.NeverStarted Then
            Return Localization.T("Трансляция не начата.")
        End If
        Return Localization.T("Трансляция остановлена.")
    End Function

    ''' <summary>FMSWIN-1606 (DEVICE-EXCHANGE item DU): the one line about the exchange server while on air. This program holds
    ''' one producer entry with no name of its own, so the caption "exchange server" names it without an address (item KF).
    ''' Text is "" while nothing is on air.</summary>
    Friend Function ServerLine() As (Text As String, Tone As LiveServerTone)
        If Not OnAir Then Return ("", LiveServerTone.Neutral)
        Dim status As ExchangeDeviceStatus = _readServerStatus()
        If Not ExchangeAgent OrElse (status IsNot Nothing AndAlso
                (Not status.Configured OrElse String.Equals(status.AccountKind, "guest", StringComparison.Ordinal))) Then
            Return (Localization.T("Трансляция доступна только в этой сети."), LiveServerTone.Neutral)
        End If
        If status IsNot Nothing AndAlso status.State <> ExchangeAgentState.Online AndAlso status.State <> ExchangeAgentState.Connecting Then
            Return (ExchangeDeviceText.TableText(ServerFailureRow(status)), LiveServerTone.Failed)
        End If
        Dim st As LiveProducerState = _readState()
        Dim id As String = If(Not String.IsNullOrEmpty(_session.OnAirBroadcastId), _session.OnAirBroadcastId, st?.BroadcastId)
        Dim answer = _readServerAnswer(id)
        If answer.Listed Then
            If UploadBytesPerSecond() > 0L Then
                Return (Localization.T("Трансляция на сервере, идёт раздача потока через сервер."), LiveServerTone.Listed)
            End If
            Return (Localization.T("Трансляция на сервере."), LiveServerTone.Listed)
        End If
        If Not String.IsNullOrEmpty(_session.ExchangeNote) Then Return (_session.ExchangeNote, LiveServerTone.Failed)
        If answer.Refusal.HasValue Then
            Return (LiveStartRefusals.StartRefusalLine(answer.Refusal.Value, st IsNot Nothing AndAlso st.LanEndpointOn), LiveServerTone.Failed)
        End If
        Return (Localization.T("Трансляция объявляется на сервере.."), LiveServerTone.Neutral)
    End Function

    Private Shared Function ServerFailureRow(status As ExchangeDeviceStatus) As ConnectionDiagnosisMessage
        Select Case status.State
            Case ExchangeAgentState.Reconnecting
                Select Case status.LastReason
                    Case "session-replaced" : Return ConnectionDiagnosisMessages.SessionReplaced
                    Case "rate-limited" : Return ConnectionDiagnosisMessages.RateLimited
                    Case "capacity" : Return ConnectionDiagnosisMessages.Capacity
                    Case Else : Return ConnectionDiagnosisMessages.UnreachableServer
                End Select
            Case ExchangeAgentState.SignInAgain
                Select Case status.LastReason
                    Case "device-revoked" : Return ConnectionDiagnosisMessages.DeviceRevoked
                    Case "signed-out" : Return ConnectionDiagnosisMessages.SignedOut
                    Case Else : Return ConnectionDiagnosisMessages.BadCredentials
                End Select
            Case ExchangeAgentState.PinMismatch
                Return ConnectionDiagnosisMessages.CertificateChanged
            Case ExchangeAgentState.UpdateNeeded
                Return ConnectionDiagnosisMessages.VersionUnsupported
            Case Else
                Return ConnectionDiagnosisMessages.Unavailable
        End Select
    End Function

    Friend Function ListenersText() As String
        Dim st As LiveProducerState = _readState()
        If st IsNot Nothing AndAlso Not String.IsNullOrEmpty(st.RelayUrl) Then
            Dim relay As Integer? = _onAir.RelayListeners
            If relay.HasValue Then
                Return (_onAir.Listeners + relay.Value).ToString(CultureInfo.CurrentCulture)
            End If
            Return Localization.TF("{0} (зрители через сервер не учитываются)", _onAir.Listeners)
        End If
        Return _onAir.Listeners.ToString(CultureInfo.CurrentCulture)
    End Function

    Friend Function UploadBytesPerSecond() As Long
        If Not OnAir Then Return 0L
        Dim st As LiveProducerState = _readState()
        If st Is Nothing OrElse Not st.Running Then Return 0L
        Return Math.Max(0L, st.UploadBytesPerSecond)
    End Function

    Friend Function UploadRateText() As String
        Return FormatUploadRate(UploadBytesPerSecond())
    End Function

    Friend Shared Function FormatUploadRate(bytesPerSecond As Long) As String
        Dim clamped As Long = Math.Max(0L, bytesPerSecond)
        If clamped < 1024L Then
            Return Localization.TF("{0} Б/с", clamped.ToString(CultureInfo.CurrentCulture))
        End If
        If clamped < 1024L * 1024L Then
            Return Localization.TF("{0} КБ/с", (clamped / 1024.0).ToString("F1", CultureInfo.CurrentCulture))
        End If
        Return Localization.TF("{0} МБ/с", (clamped / (1024.0 * 1024.0)).ToString("F1", CultureInfo.CurrentCulture))
    End Function

    Friend Function ElapsedText(nowUtc As Date) As String
        Dim started As Date = _onAir.StartedAtUtc
        If started = Date.MinValue Then
            Dim st As LiveProducerState = _readState()
            If st IsNot Nothing AndAlso st.Running Then started = st.StartedAtUtc
        End If
        If Not OnAir OrElse started = Date.MinValue Then Return "0:00:00"
        Return LiveOnAirState.ElapsedText(nowUtc - started)
    End Function

    Friend Function ElapsedNowText() As String
        Return ElapsedText(_clockUtc())
    End Function

    Friend Shared Function GainText(gain As Double) As String
        Return String.Format(CultureInfo.InvariantCulture, "x{0:0.0}", gain)
    End Function

    Friend Function HandoverNote() As String
        If Not OnAir Then
            If Casting Then Return Localization.TF("Воспроизводится на: {0}", _session.CastReceiverName)
            If HasAccountBroadcasts Then Return Localization.T("В учётной записи есть активные трансляции. Вы можете воспроизвести их на другом устройстве.")
            Return Localization.T("Доступно, когда идёт трансляция.")
        End If
        If Not HandOffReady Then Return LiveStartRefusals.HandOffRefusal(_readState())
        ' No hand-out form carries the link password (LiveProducerDescriptorWriter), so it travels separately.
        If _session.EffectiveLinkPassword.Length > 0 Then
            Return Localization.T("Пароль не входит в ссылку, код, файл и QR-код. Передайте его зрителям отдельно.")
        End If
        Return Localization.T("Пароль не задан: посмотреть сможет любой, у кого есть ссылка, код, файл или QR-код.")
    End Function

    Friend Function HandoverNoteIsWarning() As Boolean
        Return OnAir AndAlso Not HandOffReady
    End Function

    Friend Function HandOffRefusalText() As String
        Return LiveStartRefusals.HandOffRefusal(_readState())
    End Function

    Friend Function AirSummary() As String
        If Not OnAir Then
            If Casting Then Return Localization.TF("Воспроизводится на: {0}", _session.CastReceiverName)
            Return Localization.T("Не в эфире")
        End If
        Return Localization.TF("В эфире: {0}, {1}, слушателей: {2}",
                               SourceDisplayName(), ElapsedText(_clockUtc()), _onAir.TotalListeners)
    End Function

    Friend Function SourceSummary() As String
        If Not SourceChosen Then Return Localization.T("Не выбрано")
        Select Case Kind
            Case LiveSessionKind.SystemAudio : Return Localization.T("Системный звук")
            Case LiveSessionKind.Screen : Return Localization.T("Экран")
            Case LiveSessionKind.Camera : Return Localization.T("Камера")
            Case Else : Return Localization.T("Микрофон")
        End Select
    End Function

    Friend Function HandoverSummary() As String
        If Not OnAir Then
            If Casting Then Return Localization.TF("Воспроизводится на: {0}", _session.CastReceiverName)
            If HasAccountBroadcasts Then Return Localization.T("Воспроизвести на другом устройстве..")
            Return Localization.T("Доступно, когда идёт трансляция.")
        End If
        Return Localization.T("Ссылка, код, файл, QR-код")
    End Function

    Friend Function OptionsSummary() As String
        Dim limit As String = If(_session.MaxListeners <= 0,
                                 Localization.T("без ограничений"),
                                 _session.MaxListeners.ToString(CultureInfo.CurrentCulture))
        Return Localization.TF("В вашей сети; через сервер: {0}", limit)
    End Function

    Private Function SourceDisplayName() As String
        If Not String.IsNullOrEmpty(_onAir.SourceName) Then Return _onAir.SourceName
        Dim st As LiveProducerState = _readState()
        If st IsNot Nothing AndAlso Not String.IsNullOrEmpty(st.DisplayTitle()) Then Return st.DisplayTitle()
        Return SourceSummary()
    End Function

    ' --- subscription (events + 1 s tick on air, KH-2 fallback) ---

    Friend Function Subscribe(changed As Action) As IDisposable
        If changed Is Nothing Then Return New EmptyDisposable()
        Return New PageSubscription(Me, changed)
    End Function

    Private NotInheritable Class EmptyDisposable
        Implements IDisposable
        Public Sub Dispose() Implements IDisposable.Dispose
        End Sub
    End Class

    Private NotInheritable Class PageSubscription
        Implements IDisposable

        Private ReadOnly _owner As LiveBroadcastPageModel
        Private ReadOnly _changed As Action
        Private ReadOnly _onAirHandler As Action(Of LiveOnAirChange)
        Private ReadOnly _sessionHandler As Action(Of LiveSessionChange)
        Private ReadOnly _filledHandler As Action
        Private ReadOnly _refusedHandler As Action(Of String, ExchangeRefusal)
        Private ReadOnly _castStoppedHandler As Action(Of String, String)
        Private ReadOnly _endpointsHandler As EventHandler
        Private ReadOnly _levelHandler As Action(Of Double)
        Private ReadOnly _controller As LiveBroadcastController
        Private ReadOnly _agent As ExchangeDeviceAgent
        Private ReadOnly _tick As Timer
        Private _lastLevelTickMs As Long
        Private _disposed As Integer

        Friend Sub New(owner As LiveBroadcastPageModel, changed As Action)
            _owner = owner
            _changed = changed

            _onAirHandler = Sub(change)
                                If Volatile.Read(_disposed) <> 0 Then Return
                                If change = LiveOnAirChange.Stopped OrElse change = LiveOnAirChange.SourceEnded Then
                                    _owner.LevelPeak = 0
                                End If
                                UpdateTick()
                                _changed()
                            End Sub
            _filledHandler = Sub()
                                 If Volatile.Read(_disposed) <> 0 Then Return
                                 _owner.ClearStaleWindow(persist:=_owner.AttachLiveEvents)
                                 _changed()
                             End Sub

            AddHandler _owner._onAir.Changed, _onAirHandler
            AddHandler _owner._sources.Filled, _filledHandler

            If _owner.AttachLiveEvents Then
                _sessionHandler = Sub(change)
                                      If Volatile.Read(_disposed) <> 0 Then Return
                                      If change = LiveSessionChange.Stopped OrElse change = LiveSessionChange.SourceEnded Then
                                          _owner.LevelPeak = 0
                                      End If
                                      UpdateTick()
                                      _changed()
                                  End Sub
                _refusedHandler = Sub(broadcastId, refusal)
                                      If Volatile.Read(_disposed) <> 0 Then Return
                                      Dim st As LiveProducerState = _owner._readState()
                                      Dim lanOn As Boolean = st IsNot Nothing AndAlso st.LanEndpointOn
                                      Dim note As String = LiveStartRefusals.ExchangeNote(broadcastId, refusal, _owner._session.OnAirBroadcastId, lanOn)
                                      If note.Length > 0 Then
                                          _owner._session.ExchangeNote = note
                                          _changed()
                                      End If
                                  End Sub
                _endpointsHandler = Sub(sender, e)
                                        If Volatile.Read(_disposed) <> 0 Then Return
                                        _changed()
                                    End Sub
                _levelHandler = Sub(peak)
                                    If Volatile.Read(_disposed) <> 0 Then Return
                                    _owner.LevelPeak = Math.Max(0.0, Math.Min(1.0, peak))
                                    Dim nowMs As Long = Environment.TickCount64
                                    Dim prevMs As Long = Volatile.Read(_lastLevelTickMs)
                                    If nowMs - prevMs >= 100 AndAlso Interlocked.CompareExchange(_lastLevelTickMs, nowMs, prevMs) = prevMs Then
                                        _changed()
                                    End If
                                End Sub

                AddHandler LiveBroadcastSession.Current.Changed, _sessionHandler
                AddHandler LiveBroadcastHost.ExchangeStartRefused, _refusedHandler
                _agent = ExchangeDeviceHost.Current
                If _agent IsNot Nothing Then
                    _castStoppedHandler = Sub(broadcastId, receiverDeviceId)
                                              If Volatile.Read(_disposed) <> 0 Then Return
                                              LiveCastFlow.ClearIfStopped(broadcastId, receiverDeviceId, _owner._session,
                                                                          Sub() LiveBroadcastSession.Current.Raise(LiveSessionChange.CastChanged))
                                          End Sub
                    AddHandler _agent.CastStopped, _castStoppedHandler
                End If
                _controller = LiveBroadcastHost.Controller()
                AddHandler _controller.EndpointsChanged, _endpointsHandler
                AddHandler _controller.AudioLevel, _levelHandler
                _tick = New Timer(AddressOf OnTick, Nothing, Timeout.Infinite, Timeout.Infinite)
                UpdateTick()
            End If
        End Sub

        Private Sub UpdateTick()
            If _tick Is Nothing OrElse Volatile.Read(_disposed) <> 0 Then Return
            Try
                If _owner.OnAir Then
                    _tick.Change(1000, 1000)
                Else
                    _tick.Change(Timeout.Infinite, Timeout.Infinite)
                End If
            Catch
            End Try
        End Sub

        Private Sub OnTick(state As Object)
            If Volatile.Read(_disposed) <> 0 Then Return
            If Not _owner.OnAir Then
                UpdateTick()
                Return
            End If
            _changed()
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
            RemoveHandler _owner._onAir.Changed, _onAirHandler
            RemoveHandler _owner._sources.Filled, _filledHandler
            If _sessionHandler IsNot Nothing Then RemoveHandler LiveBroadcastSession.Current.Changed, _sessionHandler
            If _refusedHandler IsNot Nothing Then RemoveHandler LiveBroadcastHost.ExchangeStartRefused, _refusedHandler
            If _agent IsNot Nothing AndAlso _castStoppedHandler IsNot Nothing Then RemoveHandler _agent.CastStopped, _castStoppedHandler
            If _controller IsNot Nothing Then
                If _endpointsHandler IsNot Nothing Then RemoveHandler _controller.EndpointsChanged, _endpointsHandler
                If _levelHandler IsNot Nothing Then RemoveHandler _controller.AudioLevel, _levelHandler
            End If
            _tick?.Dispose()
        End Sub
    End Class

End Class
