Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

''' <summary>The source kind of a live session (FMSWIN-0393 stage 16-A1a, structure/sm-broadcasts.md 10.3).</summary>
Friend Enum LiveSessionKind
    Microphone = 0
    SystemAudio = 1
    Screen = 2
    Camera = 3
End Enum

''' <summary>The audio source accompanying a video broadcast (FMSWIN-0882).</summary>
Friend Enum LiveVideoAudioSource
    None = 0
    Microphone = 1
    SystemAudio = 2
End Enum

''' <summary>Why the session is idle.</summary>
Friend Enum LiveIdleCause
    NeverStarted = 0
    Stopped = 1
    SourceEnded = 2
End Enum

''' <summary>The one live session record of the process: the choices of the person and the mirrors of the stored values. Pure
''' state; the hive is touched only by LoadStored / SaveStored.</summary>
Friend NotInheritable Class LiveSessionState

    Private Shared ReadOnly _current As New LiveSessionState()

    Friend Shared ReadOnly Property Current As LiveSessionState
        Get
            Return _current
        End Get
    End Property

    ''' <summary>A fresh instance for facts; never the process one.</summary>
    Friend Shared Function ForTest() As LiveSessionState
        Return New LiveSessionState()
    End Function

    Private Sub New()
    End Sub

    ' --- session members ---
    Private _kind As LiveSessionKind = LiveSessionKind.Screen
    Private _sourceChosen As Boolean

    Friend Property Kind As LiveSessionKind
        Get
            Return _kind
        End Get
        Set(value As LiveSessionKind)
            _kind = value
            _sourceChosen = True
        End Set
    End Property

    Friend Property SourceChosen As Boolean
        Get
            Return _sourceChosen
        End Get
        Set(value As Boolean)
            _sourceChosen = value
        End Set
    End Property
    Friend Property SourceTitle As String = ""
    Friend Property ScreenAudio As LiveVideoAudioSource = LiveVideoAudioSource.SystemAudio
    Friend Property CameraAudio As LiveVideoAudioSource = LiveVideoAudioSource.Microphone

    ''' <summary>The link password of this process, never stored. It starts generated: LIVE-BROADCAST items R and Z.1 say an
    ''' empty field is not the choice "no password", which is <see cref="NoPassword"/> alone.</summary>
    Friend Property LinkPassword As String = LiveBroadcastSession.NewPassword()
    Friend Property NoPassword As Boolean

    ''' <summary>What the broadcast is protected with: "" when the person chose no password.</summary>
    Friend ReadOnly Property EffectiveLinkPassword As String
        Get
            Return If(NoPassword, "", If(LinkPassword, "").Trim())
        End Get
    End Property

    Friend Shared Function DefaultVideoAudioFor(kind As LiveSessionKind) As LiveVideoAudioSource
        Select Case kind
            Case LiveSessionKind.Screen : Return LiveVideoAudioSource.SystemAudio
            Case LiveSessionKind.Camera : Return LiveVideoAudioSource.Microphone
            Case Else : Return LiveVideoAudioSource.None
        End Select
    End Function

    Friend Property VideoAudio As LiveVideoAudioSource
        Get
            Select Case Kind
                Case LiveSessionKind.Screen : Return ScreenAudio
                Case LiveSessionKind.Camera : Return CameraAudio
                Case Else : Return LiveVideoAudioSource.None
            End Select
        End Get
        Set(value As LiveVideoAudioSource)
            Select Case Kind
                Case LiveSessionKind.Screen : ScreenAudio = value
                Case LiveSessionKind.Camera : CameraAudio = value
            End Select
        End Set
    End Property

    Friend Property NoSound As Boolean
        Get
            Return VideoAudio = LiveVideoAudioSource.None
        End Get
        Set(value As Boolean)
            If value Then
                VideoAudio = LiveVideoAudioSource.None
            ElseIf VideoAudio = LiveVideoAudioSource.None Then
                VideoAudio = DefaultVideoAudioFor(Kind)
            End If
        End Set
    End Property
    Friend Property MonitorIndex As Integer
    Friend Property WindowTitle As String = ""
    Friend Property WindowProcess As String = ""
    Friend Property CameraIndex As Integer
    Friend Property CameraModeIndex As Integer = -1
    Friend Property OnAirBroadcastId As String = ""
    Friend Property CastBroadcastId As String = ""
    Friend Property CastReceiverId As String = ""
    Friend Property CastReceiverName As String = ""
    Friend Property ExchangeNote As String = ""
    Friend Property LastRefusal As String = ""
    Friend Property IdleCause As LiveIdleCause = LiveIdleCause.NeverStarted
    Friend Property FileNumber As Integer

    ' --- mirrors of stored values ---
    Friend Property Title As String = ""
    Friend Property AudioBitrateKbps As Integer = LiveProducerContract.DefaultAudioBitrateKbps
    Friend Property MicrophoneGain As Double = 1.0
    Friend Property AudioPort As Integer = LiveProducerContract.DefaultAudioPort
    Friend Property MaxListeners As Integer
    Friend Property ShowCursor As Boolean = True
    Friend Property AllowLanVideoViewers As Boolean
    Friend Property OnAirChip As Boolean = True

    ''' <summary>Reads the stored values (the members Live_Broadcast_Form.LoadSettingsIntoUi reads).</summary>
    Friend Sub LoadStored()
        Dim settings As LiveProducerSettings = LiveBroadcastOptions.ForHive().Load()
        AudioPort = LiveProducerSettings.ClampPort(settings.AudioPort)
        AudioBitrateKbps = settings.AudioBitrateKbps
        Title = settings.Title
        MaxListeners = settings.MaxListeners
        MicrophoneGain = LiveProducerSettings.ClampGain(settings.MicrophoneGain)
        MonitorIndex = settings.ScreenMonitorIndex
        WindowTitle = settings.ScreenWindowTitle
        WindowProcess = settings.ScreenWindowProcess
        CameraIndex = settings.CameraDeviceIndex
        CameraModeIndex = settings.CameraModeIndex
        ShowCursor = settings.ScreenCursor
        AllowLanVideoViewers = settings.AllowLanVideoViewers
        OnAirChip = settings.OnAirChip
    End Sub

    ''' <summary>Writes the members Live_Broadcast_Form.SaveSettingsFromUi writes. AllowLanVideoViewers and ShowCursor are not
    ''' written here (ticket L0332): LiveBroadcastOptions owns them, and the hive is reloaded first so a stale copy never wins.</summary>
    Friend Sub SaveStored()
        Dim settings As LiveProducerSettings = LiveBroadcastOptions.ForHive().Load()
        settings.AudioPort = AudioPort
        settings.AudioBitrateKbps = AudioBitrateKbps
        settings.Title = If(Title, "").Trim()
        settings.MaxListeners = MaxListeners
        settings.MicrophoneGain = MicrophoneGain
        settings.ScreenMonitorIndex = Math.Max(0, MonitorIndex)
        settings.ScreenWindowTitle = If(WindowTitle, "")
        settings.ScreenWindowProcess = If(WindowProcess, "")
        settings.CameraDeviceIndex = Math.Max(0, CameraIndex)
        settings.CameraModeIndex = CameraModeIndex
        settings.OnAirChip = OnAirChip
        settings.Save(Sub(key, value) SaveSetting(App_name, Second_App_Name, key, value))
    End Sub

    ''' <summary>Clears only the remembered screen window in memory and optionally in the hive (FMSWIN-1402),
    ''' reloading first so unrelated stored keys are never overwritten.</summary>
    Friend Sub ClearScreenWindow(Optional persist As Boolean = False)
        WindowTitle = ""
        WindowProcess = ""
        If Not persist Then Return
        Dim settings As LiveProducerSettings = LiveBroadcastOptions.ForHive().Load()
        settings.ScreenWindowTitle = ""
        settings.ScreenWindowProcess = ""
        settings.Save(Sub(key, value) SaveSetting(App_name, Second_App_Name, key, value))
    End Sub

    ''' <summary>Never includes the link password.</summary>
    Public Overrides Function ToString() As String
        Return $"LiveSessionState(Kind={Kind}, Idle={IdleCause}, OnAir={OnAirBroadcastId}, Port={AudioPort})"
    End Function

End Class
